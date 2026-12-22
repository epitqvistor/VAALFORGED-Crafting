namespace Forge.Server.Tests;

public class GameFixtureTests
{
    [Fact]
    public void DeleteStale_OnlyOldTestFolders()
    {
        string root = Directory.CreateTempSubdirectory("forge-stale-").FullName;
        try
        {
            foreach (string name in new[] { "forge-server-tests-old", "forge-server-tests-new", "other-old" })
            {
                string folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
                File.WriteAllText(Path.Combine(folder, "client.db"), "");
                if (name.EndsWith("old")) Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow.AddDays(-2));
            }
            GameFixture.DeleteStale(root);
            Assert.Equal(["forge-server-tests-new", "other-old"], Directory.EnumerateDirectories(root).Select(Path.GetFileName).Order());
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
