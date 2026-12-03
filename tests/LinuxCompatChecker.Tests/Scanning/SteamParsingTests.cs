using LinuxCompatChecker.Core.Scanning.Steam;

namespace LinuxCompatChecker.Tests.Scanning;

public sealed class SteamParsingTests
{
    internal const string ModernLibraryFolders = """
        "libraryfolders"
        {
        	"0"
        	{
        		"path"		"C:\\Program Files (x86)\\Steam"
        		"label"		""
        		"contentid"		"7287135219341385245"
        		"totalsize"		"0"
        		"update_clean_bytes_tally"		"2786937510"
        		"time_last_update_verified"		"1717000000"
        		"apps"
        		{
        			"228980"		"406702316"
        			"570"		"38497316721"
        		}
        	}
        	"1"
        	{
        		"path"		"D:\\SteamLibrary"
        		"label"		"Games SSD"
        		"contentid"		"3411883838372781125"
        		"totalsize"		"1000203087872"
        		"apps"
        		{
        			"1172470"		"78911092736"
        		}
        	}
        }
        """;

    internal const string LegacyLibraryFolders = """
        "LibraryFolders"
        {
        	"TimeNextStatsReport"		"1597400000"
        	"ContentStatsID"		"-4558329393203734785"
        	"1"		"D:\\SteamLibrary"
        	"2"		"E:\\Games\\Steam"
        }
        """;

    internal static string Manifest(int appId, string name, string installDir = "Some Dir") => $$"""
        "AppState"
        {
        	"appid"		"{{appId}}"
        	"universe"		"1"
        	"LauncherPath"		"C:\\Program Files (x86)\\Steam\\steam.exe"
        	"name"		"{{name}}"
        	"StateFlags"		"4"
        	"installdir"		"{{installDir}}"
        	"LastUpdated"		"1716412345"
        	"SizeOnDisk"		"38497316721"
        	"buildid"		"14309327"
        	"UserConfig"
        	{
        		"language"		"english"
        	}
        	"InstalledDepots"
        	{
        		"373301"
        		{
        			"manifest"		"7414468405546453453"
        			"size"		"38497316721"
        		}
        	}
        }
        """;

    [Fact]
    public void Parses_modern_nested_libraryfolders()
    {
        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\SteamLibrary"], SteamFileParser.ParseLibraryFolders(ModernLibraryFolders));
    }

    [Fact]
    public void Parses_legacy_flat_libraryfolders()
    {
        Assert.Equal([@"D:\SteamLibrary", @"E:\Games\Steam"], SteamFileParser.ParseLibraryFolders(LegacyLibraryFolders));
    }

    [Fact]
    public void Empty_libraryfolders_yields_no_paths()
    {
        Assert.Empty(SteamFileParser.ParseLibraryFolders("\"libraryfolders\"\n{\n}\n"));
    }

    [Fact]
    public void Parses_app_manifest_appid_and_name()
    {
        var manifest = SteamFileParser.ParseAppManifest(Manifest(570, "Dota 2", "dota 2 beta"));

        Assert.Equal(new SteamAppManifest(570, "Dota 2"), manifest);
    }

    [Theory]
    [InlineData("\"AppState\"\n{\n\t\"name\"\t\t\"No Id\"\n}")]
    [InlineData("\"AppState\"\n{\n\t\"appid\"\t\t\"abc\"\n\t\"name\"\t\t\"Bad Id\"\n}")]
    [InlineData("\"AppState\"\n{\n\t\"appid\"\t\t\"0\"\n\t\"name\"\t\t\"Zero\"\n}")]
    [InlineData("\"AppState\"\n{\n\t\"appid\"\t\t\"10\"\n}")]
    [InlineData("\"SomethingElse\"\n{\n}")]
    public void Incomplete_manifests_return_null(string acf)
    {
        Assert.Null(SteamFileParser.ParseAppManifest(acf));
    }

    [Theory]
    [InlineData("\"AppState\"\n{\n\t\"appid\" \"10\"")]
    [InlineData("\"AppState\"\n{\n\t\"name\" \"unterminated")]
    [InlineData("}")]
    public void Malformed_documents_throw_format_exception(string text)
    {
        Assert.Throws<FormatException>(() => VdfParser.Parse(text));
    }

    [Fact]
    public void Vdf_supports_escapes_comments_unquoted_tokens_and_conditionals()
    {
        const string text = """
            // comment line
            root
            {
                "quoted"    "say \"hi\"\\there\n"   // trailing comment
                unquoted    value
                "conditional"   "win"   [$WIN32]
                nested { "k" "v" }
            }
            """;

        var root = VdfParser.Parse(text)["root"]!;

        Assert.Equal("say \"hi\"\\there\n", root.GetString("quoted"));
        Assert.Equal("value", root.GetString("UNQUOTED"));
        Assert.Equal("win", root.GetString("conditional"));
        Assert.Equal("v", root["nested"]!.GetString("k"));
    }

    [Theory]
    [InlineData(228980, "Steamworks Common Redistributables", true)]
    [InlineData(1628350, "Steam Linux Runtime 3.0 (sniper)", true)]
    [InlineData(2805730, "Proton 9.0", true)]
    [InlineData(1493710, "Proton Experimental", true)]
    [InlineData(999999901, "Proton Hotfix", true)]
    [InlineData(999999902, "Proton EasyAntiCheat Runtime", true)]
    [InlineData(999999903, "Steam Linux Runtime - Soldier", true)]
    [InlineData(243750, "Source SDK Base 2013 Multiplayer", true)]
    [InlineData(570, "Dota 2", false)]
    [InlineData(1172470, "Apex Legends", false)]
    [InlineData(1245620, "ELDEN RING", false)]
    public void Steam_tools_and_runtimes_are_excluded(int appId, string name, bool excluded)
    {
        Assert.Equal(excluded, SteamLibraryScanner.IsExcluded(new SteamAppManifest(appId, name)));
    }
}
