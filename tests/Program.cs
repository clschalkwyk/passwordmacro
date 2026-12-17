using PasswordMacro.Models;
using PasswordMacro.Windows;
using PasswordMacro.Services;
using System.Reflection;
using System.Windows.Controls;

class Smoke
{
    static int count;
    static void Check(bool result)
    {
        if (!result) throw new Exception($"Failed check {count+1}");
        count++;
    }
    [STAThread]
    static void Main()
    {
        var app = new PasswordMacro.App();
        var devices = new DevicesView();
        Check(devices.FindName("Devices") != null);
        DeviceChecks.Run();
        var settings = new AppSettings { AllowedProcesses = ["Foo.Bar.exe", "foo.bar", "WindowsTerminal"] };
        SettingsStore.Validate(settings);
        SettingsStore.Validate(settings);
        Check(settings.AllowedProcesses.SequenceEqual(new[]{"Foo.Bar","WindowsTerminal"}));
        foreach (var name in new[]{"*", "", @"C:\foo.exe", "a/b", ".exe"})
        {
            try { SettingsStore.Validate(new AppSettings { AllowedProcesses = [name] }); throw new Exception("invalid process"); }
            catch (ArgumentException) { count++; }
        }
        var method = typeof(CredentialStore).GetMethod("ValidatePassword", BindingFlags.NonPublic|BindingFlags.Static)!;
        var validate = method.CreateDelegate<Action<string>>();
        foreach (var value in new[]{"", "\t", "a\n", "b\r", "\0", "\u2028", "\u001b", new string('x',1281)})
        {
            try { validate(value); throw new Exception("invalid password"); }
            catch (ArgumentException) { count++; }
        }
        validate(new string('x',1280));
        validate("☎️∆a🙂");
        PasswordEntry[] entries = [new("Work cloud","1"),new("Cloud personal","2")];
        Check(PasswordEntry.Filter(entries,"CLOUD")[0] == entries[1]);
        Check(PasswordEntry.Filter(entries,"cloud Wo").Single() == entries[0]);
        Check(PasswordEntry.Filter(entries,"xyz").Length == 0);
        var policy = PasswordEntry.CreatePolicy("Code.exe, code, Foo.Bar.exe");
        var limited = new PasswordEntry("Limited", "3", policy);
        Check(limited.RestrictedApps == "Code,Foo.Bar");
        Check(limited.Allows("CODE") && limited.Allows("Foo.Bar"));
        Check(!limited.Allows("Foo") && !limited.Allows("demo"));
        Check(entries[0].Allows("demo"));
        Check((limited with { Policy = "" }).Allows("demo"));
        Check(!(limited with { Policy = "unknown" }).Allows("Code"));
        Check(!(limited with { Policy = policy + ",*" }).Allows("Code"));
        Check((limited with { Policy = null }) != limited);
        foreach (var names in new[] { " ", ",", "Code,*", @"C:\Code.exe", new string('z', 256) })
        {
            try { PasswordEntry.CreatePolicy(names); throw new Exception("bad policy"); }
            catch (ArgumentException) { count++; }
        }
        var denied = new PopupWindow([limited], new TargetWindow(0,0,"demo","Sample"),null!,null!);
        Check(!((System.Windows.Controls.Button)denied.FindName("TypeButton")).IsEnabled);
        Check(((System.Windows.Controls.ListBox)denied.FindName("EntryList")).Items.Count == 0);
        denied.Close();
        var popup = new PopupWindow(entries, new TargetWindow(0,0,"demo","Sample"),null!,null!);
        var search = (System.Windows.Controls.TextBox)popup.FindName("SearchBox");
        var action = (System.Windows.Controls.Button)popup.FindName("TypeButton");
        search.Text = "xyz";
        Check(!action.IsEnabled);
        search.Text = "work";
        Check(action.IsEnabled);
        popup.Close();
        Console.WriteLine($"{count} checks passed plus two valid password samples");
    }
}
