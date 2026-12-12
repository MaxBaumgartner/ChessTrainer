using System.Runtime.InteropServices;

namespace ChessTrainer;

/// <summary>Reads text aloud with a voice of Windows (no download): a German one when there is one.</summary>
public static class Speech
{
    private const int Async = 1, StopPrevious = 2;
    private static readonly string[] VoiceLists =
    [
        @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech\Voices",
        @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech_OneCore\Voices"
    ];

    private static dynamic? _voice;
    private static bool _tried;

    /// <summary>False when only a foreign voice is installed.</summary>
    public static bool IsGerman { get; private set; }

    /// <summary>"e4" is read as letter and number.</summary>
    public static void SaySquare(string square) => Say($"{char.ToUpperInvariant(square[0])} {square[1]}");

    public static void Say(string text)
    {
        // Development runs stay silent.
        if (App.IsSnapshot || Voice() is not { } voice) return;
        try { voice.Speak(text, Async | StopPrevious); }
        catch (COMException) { } // no sound device
    }

    private static dynamic? Voice()
    {
        if (_tried) return _voice;
        _tried = true;
        try
        {
            if (Type.GetTypeFromProgID("SAPI.SpVoice") is not { } type) return null;
            _voice = Activator.CreateInstance(type);
            if (German() is { } german)
            {
                _voice!.Voice = german;
                IsGerman = true;
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        return _voice;
    }

    private static object? German()
    {
        if (Type.GetTypeFromProgID("SAPI.SpObjectTokenCategory") is not { } type) return null;
        foreach (string list in VoiceLists)
        {
            try
            {
                dynamic category = Activator.CreateInstance(type)!;
                category.SetId(list, false);
                dynamic tokens = category.EnumerateTokens();
                for (int i = 0; i < tokens.Count; i++)
                {
                    dynamic token = tokens.Item(i);
                    // Language ids in hex: 407 Germany, 807 Switzerland, C07 Austria.
                    string language = token.GetAttribute("Language");
                    if (language.Split(';')[0].EndsWith("07", StringComparison.Ordinal)) return token;
                }
            }
            catch (COMException) { } // this list does not exist
        }
        return null;
    }
}
