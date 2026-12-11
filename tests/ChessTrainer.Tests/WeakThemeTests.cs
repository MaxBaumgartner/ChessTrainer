using ChessTrainer.Core.Training;

namespace ChessTrainer.Tests;

public class WeakThemeTests
{
    [Fact]
    public void WeakThemesComeMuchMoreOften()
    {
        var scores = new Dictionary<string, ThemeScore>
        {
            ["fork"] = new() { Tried = 20, Solved = 4 },   // 20 %
            ["pin"] = new() { Tried = 20, Solved = 18 },   // 90 %
        };
        var random = new Random(3);
        var picks = Enumerable.Range(0, 2000).Select(_ => WeakThemes.Pick(["fork", "pin"], scores, random)).ToList();
        int fork = picks.Count(t => t == "fork");
        Assert.True(fork > 1600, $"fork {fork} of 2000");
        Assert.True(fork < 2000); // strong themes still come up
    }

    [Fact]
    public void OneMissDoesNotCountLikeAWeakTheme()
    {
        var oneMiss = new ThemeScore { Tried = 1, Solved = 0 };
        var weak = new ThemeScore { Tried = 30, Solved = 6 };
        Assert.True(WeakThemes.Weight(weak) > WeakThemes.Weight(oneMiss));
        Assert.Equal(0.5, WeakThemes.Share(null));
    }

    [Fact]
    public void TheSettingIsSaved()
    {
        string path = Path.Combine(Path.GetTempPath(), "ct-weak-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            new Progress { PreferWeakThemes = true }.Save(path);
            Assert.True(Progress.Load(path).PreferWeakThemes);
        }
        finally { File.Delete(path); }
    }
}
