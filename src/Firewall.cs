using System;
using System.Runtime.InteropServices;

internal static class Firewall
{
    // A matching block is a diagnostic hint. Scope, interfaces and router ACLs can further qualify it.
    public static bool HasBlock(string executable)
    {
        try
        {
            Type type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (type == null) return false;
            dynamic policy = Activator.CreateInstance(type);
            int profiles = policy.CurrentProfileTypes;
            foreach (dynamic rule in policy.Rules)
            {
                try
                {
                    if (rule.Direction != 1 || rule.Action != 0 || !rule.Enabled || (rule.Profiles & profiles) == 0)
                        continue;
                    string path = rule.ApplicationName;
                    if (!String.IsNullOrWhiteSpace(path) &&
                        String.Equals(Environment.ExpandEnvironmentVariables(path), executable, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                finally { Marshal.ReleaseComObject(rule); }
            }
        }
        catch (COMException) { }
        catch (UnauthorizedAccessException) { }
        catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        return false;
    }
}
