namespace LinuxCompatChecker.Tests;

internal static class TestData
{
    public static string DataDirectory => Path.Combine(AppContext.BaseDirectory, "data");

    public static string AppsDbPath => Path.Combine(DataDirectory, "apps-db.json");

    public static string SchemaPath => Path.Combine(DataDirectory, "apps-db.schema.json");

    public static string ReadAppsDb() => File.ReadAllText(AppsDbPath);

    public static string ReadSchema() => File.ReadAllText(SchemaPath);
}
