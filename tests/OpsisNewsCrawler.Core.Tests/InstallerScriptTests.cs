using System.Text.RegularExpressions;
using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

/// <summary>
/// The Pascal part of the setup cannot be run in a unit test, but its constants can be compared with the ones of the program. Until 0.19.0 the setup looked for the
/// per-user uninstall entry under a key with TWO opening braces (a typo: "{{" is the escape of [Setup] values, not of Pascal strings), never found it and never removed
/// the old copy: the installer end-to-end test on a clean machine showed it.
/// </summary>
public class InstallerScriptTests
{
    private static string Iss()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "OpsisNewsCrawler.iss");
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new FileNotFoundException("OpsisNewsCrawler.iss not found above the test folder");
    }

    [Fact]
    public void ThePascalUninstallKeyIsTheOneOfTheProgramAndTheAppIdOfTheSetup()
    {
        var iss = Iss();
        var constant = Regex.Match(iss, @"OldUninstallKey\s*=\s*'([^']+)'").Groups[1].Value;
        Assert.Equal(InstallMigration.UninstallKey, constant);
        Assert.DoesNotContain("{{", constant);
        var appId = Regex.Match(iss, @"^AppId=\{\{([0-9A-Fa-f\-]+)\}", RegexOptions.Multiline).Groups[1].Value;
        Assert.Equal("{" + appId + "}_is1", InstallMigration.UninstallKey.Split('\\').Last());
    }

    [Fact]
    public void NoPascalStringOfTheScriptCarriesADoubleBrace()
    {
        // inside [Code] only the ISPP form "{{#Name}}" (a brace, an ISPP value, a brace) is valid; a plain "{{" in a string never matches anything
        var code = Iss().Split("[Code]", 2)[1];
        foreach (Match m in Regex.Matches(code, @"'[^'\r\n]*\{\{[^#][^'\r\n]*'"))
            Assert.Fail("double brace in a Pascal string: " + m.Value);
    }

    [Fact]
    public void TheSetupRemovesTheStartUpValuesAtUninstallAndOfAnOldCopy()
    {
        var iss = Iss();
        Assert.Contains("RegDeleteValue(HKCU, 'Software\\Microsoft\\Windows\\CurrentVersion\\Run', '{#MyAppName}')", iss);
        Assert.Contains("usPostUninstall", iss);
        Assert.Matches(@"(?s)usPostUninstall.*RegDeleteValue\(HKCU", iss);
        Assert.Contains("Root: HKLM; Subkey: \"Software\\Microsoft\\Windows\\CurrentVersion\\Run\"; ValueName: \"{#MyAppName}\"; Flags: deletevalue", iss);   // the machine-wide value of 0.18.x
        Assert.DoesNotContain("Root: HKA; Subkey: \"Software\\Microsoft\\Windows\\CurrentVersion\\Run\"", iss);                                              // and none is written any more
    }
}

public class InstallerNoScriptEngineTests
{
    private static string Iss()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !dir.GetFiles("*.sln").Any()) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "OpsisNewsCrawler.iss"));
    }

    [Fact]
    public void TheInstallerUsesNoScriptEngineAndOnlyExplicitForceClose()
    {
        var iss = Iss();
        Assert.DoesNotContain("powershell.exe", iss, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WindowsPowerShell", iss, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("if AllowForce then", iss);
        Assert.Contains("'/F /PID ' + Pids[I]", iss);
        Assert.Contains("if SameText(Expected, ExpandFileName(Actual))", iss);
    }

    [Fact]
    public void LegacyPerUserAdmissionIsReadOnlyAndPrecedesEveryMutation()
    {
        var iss = Iss();
        var detector = iss.Split("function LegacyPerUserPresent: Boolean;", 2)[1]
            .Split("function RunValueIsMine", 2)[0];
        Assert.Contains("RegKeyExists(HKCU, OldUninstallKey)", detector);
        Assert.DoesNotContain("Exec(", detector);
        Assert.DoesNotContain("RegDelete", detector);
        Assert.DoesNotContain("DelTree(", detector);
        Assert.DoesNotContain("Exec(Uninstaller", iss);
        Assert.DoesNotContain("DelTree(Dir, True, True, True)", iss);
        var init = iss.Split("function InitializeSetup(): Boolean;", 2)[1]
            .Split("// ABI safety:", 2)[0];
        Assert.Matches(@"(?s)if LegacyPerUserPresent then\s*begin.*?Result := False;\s*Exit;.*?EndProgramsIn\(", init);
        Assert.Contains("CRAWLER_LEGACY_PER_USER_MANUAL_MIGRATION_REQUIRED", init);
        var prepare = iss.Split("function PrepareToInstall(var NeedsRestart: Boolean): String;", 2)[1]
            .Split("procedure CurPageChanged_StartupDefault", 2)[0];
        Assert.Matches(@"(?s)if LegacyPerUserPresent then\s*begin\s*Result := CustomMessage\('OldInstallRemains'\);\s*Exit;.*?PrepareP0Rollback\(", prepare);
    }
}
