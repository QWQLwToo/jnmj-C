using Jinnangdai.Common.Models;
using Jinnangdai.Common.Presentation;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class BackgroundChoiceAndToastTests
{
    [Fact]
    public void ApplyCommitsAssetAndCustomChoiceTogetherAndPersistsAcrossRestart()
    {
        string directory = Path.Combine(Path.GetTempPath(), "jnd-apply-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "settings.json"), asset = new('a', 32);
            var settings = new SettingsService(path);
            int backgrounds = 0, changes = 0;
            settings.BattleBackgroundChanged += state =>
            {
                backgrounds++;
                Assert.True(state.Enabled); Assert.Equal(asset, state.AssetId);
                Assert.Equal(new BattleBackgroundChoice("custom"), state.Choice);
                Assert.Equal(state, new SettingsService(path).Current.BattleBackground);
            };
            settings.SettingsChanged += _ => changes++;
            Assert.True(settings.ApplyBattleBackground(asset));
            Assert.Equal(1, settings.Current.BattleBackground.Revision);
            Assert.Equal(1, backgrounds); Assert.Equal(1, changes);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void ReapplyExistingAssetSelectsCustomAndRejectsOldGameChoice()
    {
        string directory = Path.Combine(Path.GetTempPath(), "jnd-apply-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var settings = new SettingsService(Path.Combine(directory, "settings.json"));
            string asset = new('a', 32);
            Assert.True(settings.SetBattleBackground(true, asset));
            Assert.True(settings.SetBattleBackgroundChoice(new("official", 11), settings.Current.BattleBackground.Revision));
            long oldRevision = settings.Current.BattleBackground.Revision;
            int notifications = 0;
            settings.BattleBackgroundChanged += _ => notifications++;
            Assert.True(settings.ApplyBattleBackground(asset));
            Assert.Equal(new BattleBackgroundChoice("custom"), settings.Current.BattleBackground.Choice);
            Assert.Equal(oldRevision + 1, settings.Current.BattleBackground.Revision);
            Assert.False(settings.SetBattleBackgroundChoice(new("official", 11), oldRevision));
            Assert.True(settings.ApplyBattleBackground(asset));
            Assert.Equal(oldRevision + 1, settings.Current.BattleBackground.Revision);
            Assert.Equal(1, notifications);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void FailedApplyRollsBackAssetAndChoiceAndRetriesAsOneChange()
    {
        string directory = Path.Combine(Path.GetTempPath(), "jnd-apply-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "settings.json"), asset = new('b', 32);
            var settings = new SettingsService(path);
            Assert.True(settings.SetBattleBackground(true, new string('a', 32)));
            Assert.True(settings.SetBattleBackgroundChoice(new("official", 11), settings.Current.BattleBackground.Revision));
            var previous = settings.Current.BattleBackground;
            int backgrounds = 0, changes = 0;
            settings.BattleBackgroundChanged += _ => backgrounds++;
            settings.SettingsChanged += _ => changes++;
            File.Delete(path); Directory.CreateDirectory(path);
            Assert.False(settings.ApplyBattleBackground(asset));
            Assert.Equal(previous, settings.Current.BattleBackground);
            Assert.Equal(0, backgrounds); Assert.Equal(0, changes);
            Assert.NotNull(settings.LastPersistenceError);
            Directory.Delete(path);
            Assert.True(settings.Save());
            var expected = new BattleBackgroundSettings(true, asset, previous.Revision + 1, new("custom"));
            Assert.Equal(expected, settings.Current.BattleBackground);
            Assert.Equal(expected, new SettingsService(path).Current.BattleBackground);
            Assert.Equal(1, backgrounds); Assert.Equal(1, changes);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void SharedChoiceRejectsStaleWritesAndSurvivesAssetReplacement()
    {
        string directory = Path.Combine(Path.GetTempPath(), "jnd-choice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "settings.json");
            var settings = new SettingsService(path);
            Assert.True(settings.SetBattleBackground(true, new string('a', 32)));
            Assert.Null(settings.Current.BattleBackground.Choice);
            var selected = new BattleBackgroundChoice("custom");
            Assert.True(settings.SetBattleBackgroundChoice(selected, 1));
            Assert.False(settings.SetBattleBackgroundChoice(new("official", 11), 1));
            Assert.Equal(selected, settings.Current.BattleBackground.Choice);
            Assert.True(settings.SetBattleBackground(true, new string('b', 32)));
            Assert.Equal(selected, new SettingsService(path).Current.BattleBackground.Choice);
            Assert.True(settings.SetBattleBackground(false, new string('b', 32)));
            Assert.Null(settings.Current.BattleBackground.Choice);
            Assert.False(settings.SetBattleBackgroundChoice(selected, settings.Current.BattleBackground.Revision));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("custom", 1, 0)]
    [InlineData("random", 0, 1)]
    [InlineData("official", 0, 0)]
    [InlineData("skin", 1, 16)]
    [InlineData("unknown", 0, 0)]
    public void InvalidSharedChoicesAreRejected(string kind, int item, int form) => Assert.False(new BattleBackgroundChoice(kind, item, true, form).IsValid);

    [Fact]
    public void ToastQueueBoundsDuplicatesAndRespectsIndependentFocusAndPointerPauses()
    {
        var queue = new SettingsToastQueue();
        var saved = queue.Push("saved", false);
        queue.Advance(TimeSpan.FromSeconds(2));
        var duplicate = queue.Push("saved", false);
        Assert.Single(queue.Items); Assert.Same(saved, duplicate);
        duplicate.PointerInside = true;
        queue.Advance(TimeSpan.FromSeconds(5)); Assert.Equal(TimeSpan.FromSeconds(3), duplicate.Remaining);
        duplicate.FocusInside = true; duplicate.PointerInside = false;
        queue.Advance(TimeSpan.FromSeconds(5)); Assert.Equal(TimeSpan.FromSeconds(3), duplicate.Remaining);
        duplicate.FocusInside = false;
        queue.Advance(TimeSpan.FromSeconds(3)); Assert.Empty(queue.Items);
        queue.Push("a", false); queue.Push("b", false); queue.Push("c", false); queue.Push("error", true);
        Assert.Equal(3, queue.Items.Count); Assert.DoesNotContain(queue.Items, x => x.Message == "a");
        queue.Advance(TimeSpan.FromSeconds(3)); Assert.Single(queue.Items);
        queue.Advance(TimeSpan.FromSeconds(5)); Assert.Empty(queue.Items);
        queue.Push("closed", true); queue.Clear(); Assert.Empty(queue.Items);
    }

    [Fact]
    public void DuplicateToastPreservesFocusAndRestartsItsLifetime()
    {
        var queue = new SettingsToastQueue();
        var entry = queue.Push("saved", false);
        queue.Advance(TimeSpan.FromSeconds(2));
        entry.FocusInside = true; entry.PointerInside = true;
        Assert.Same(entry, queue.Push("saved", false));
        queue.Advance(TimeSpan.FromSeconds(10));
        Assert.True(entry.FocusInside); Assert.True(entry.PointerInside);
        Assert.Equal(TimeSpan.FromSeconds(3), entry.Remaining);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{\"Kind\":\"unknown\"}")]
    [InlineData("{\"Kind\":\"official\",\"StaticItemId\":0}")]
    [InlineData("{\"Kind\":\"skin\",\"StaticItemId\":1,\"FormIndex\":16}")]
    public void LegacyOrInvalidChoiceKeepsAssetWithoutSelectingIt(string? choice)
    {
        string directory = Path.Combine(Path.GetTempPath(), "jnd-choice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string id = new('a', 32), path = Path.Combine(directory, "settings.json");
            File.WriteAllText(path, "{\"BattleBackground\":{\"Enabled\":true,\"AssetId\":\"" + id + "\",\"Revision\":4" +
                (choice == null ? "" : ",\"Choice\":" + choice) + "}}");
            var configuration = new SettingsService(path).Current.BattleBackground;
            Assert.True(configuration.Enabled); Assert.Equal(id, configuration.AssetId);
            Assert.Equal(4, configuration.Revision); Assert.Null(configuration.Choice);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void FailedChoiceWriteKeepsCommittedChoiceAndDoesNotNotify()
    {
        string directory = Path.Combine(Path.GetTempPath(), "jnd-choice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "settings.json");
            var settings = new SettingsService(path);
            Assert.True(settings.SetBattleBackground(true, new string('a', 32)));
            var previous = settings.Current.BattleBackground;
            int notifications = 0;
            settings.BattleBackgroundChanged += _ => notifications++;
            File.Delete(path); Directory.CreateDirectory(path);
            Assert.False(settings.SetBattleBackgroundChoice(new("custom"), previous.Revision));
            Assert.Equal(previous, settings.Current.BattleBackground);
            Assert.Equal(0, notifications); Assert.NotNull(settings.LastPersistenceError);
        }
        finally { Directory.Delete(directory, true); }
    }
}
