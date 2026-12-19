using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace TinyFPS
{
    // Start with Windows: a Task Scheduler logon task with admin rights, so no permission prompt at login.
    static class Startup
    {
        const string TaskName = "TinyFPS";

        public static bool Enable(string exePath)
        {
            string user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
            string xml =
"<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
"<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
"  <RegistrationInfo><Description>Shows an FPS counter while games are running.</Description></RegistrationInfo>\r\n" +
"  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId><Delay>PT10S</Delay></LogonTrigger></Triggers>\r\n" +
"  <Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
"  <Settings>\r\n" +
"    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
"    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
"    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
"    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
"    <Priority>5</Priority>\r\n" +
"    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>\r\n" +
"  </Settings>\r\n" +
"  <Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exePath) + "</Command>" +
"<WorkingDirectory>" + SecurityElement.Escape(Path.GetDirectoryName(exePath)) + "</WorkingDirectory></Exec></Actions>\r\n" +
"</Task>\r\n";

            string tmp = Path.Combine(Path.GetTempPath(), "TinyFPS-task.xml");
            try
            {
                File.WriteAllText(tmp, xml, Encoding.Unicode);
                return Schtasks("/Create /TN " + TaskName + " /XML \"" + tmp + "\" /F");
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
        }

        public static bool Disable()
        {
            return Schtasks("/Delete /TN " + TaskName + " /F");
        }

        static bool Schtasks(string args)
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit(10000);
                    bool ok = p.ExitCode == 0;
                    if (!ok) Log.Write("schtasks " + args + " failed: " + output.Trim());
                    return ok;
                }
            }
            catch (Exception ex)
            {
                Log.Write("schtasks failed: " + ex.Message);
                return false;
            }
        }
    }
}
