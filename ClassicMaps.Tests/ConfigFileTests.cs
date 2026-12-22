using System.IO;
using ClassicMaps.Server;
using Xunit;

namespace ClassicMaps.Tests;

public class ConfigFileTests
{
    static string Folder() => Path.Combine(Directory.CreateTempSubdirectory("cm-config").FullName, "config");

    [Theory]
    [InlineData("config.json", "\"blackoutLabs\": false")]
    [InlineData("customs-bosses.json", "\"bossBully\": { \"chance\": 0")]
    public void AMissingFileIsMadeWithTheDefaults(string name, string holds)
    {
        var path = Path.Combine(Folder(), name);
        Assert.Contains(holds, ConfigFile.Read(path));
        Assert.Contains(holds, File.ReadAllText(path));
    }

    [Fact]
    public void AFileThatIsThereIsLeftAlone()
    {
        var path = Path.Combine(Folder(), "config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{\"blackoutLabs\": true}");
        Assert.Equal("{\"blackoutLabs\": true}", ConfigFile.Read(path));
        Assert.Equal("{\"blackoutLabs\": true}", File.ReadAllText(path));
    }

    // Without its rules, classic Customs would get the bosses back.
    [Fact]
    public void AFolderThatCannotBeWrittenStillGivesTheDefaults()
    {
        var blocked = Folder();
        File.WriteAllText(blocked, "a file where the folder should be");
        Assert.Contains("bossKnight", ConfigFile.Read(Path.Combine(blocked, "customs-bosses.json")));
    }
}
