using System.Globalization;
using System.Management;

namespace Wgnest.Network.Dns;

/// <summary>
/// NRPT adapter over the inbox DnsClient WMI provider, equivalent to
/// Add/Get/Remove-DnsClientNrptRule. The dnsapi.dll NRPT exports exist but
/// their rule structures are not publicly documented in the Windows SDK,
/// so the documented WMI contract is the safer ABI here.
/// </summary>
internal sealed class WmiNrptRuleApi : INrptRuleApi
{
    private const string ScopePath = @"\\.\root\Microsoft\Windows\DNS";
    private const string ClassName = "PS_DnsClientNrptRule";

    public IReadOnlyList<NrptLiveRule> ListRules()
    {
        try
        {
            using var managementClass = CreateClass();
            using var input = managementClass.GetMethodParameters("Get");
            using var output = managementClass.InvokeMethod("Get", input, null);
            EnsureSuccess(output, "Get");

            var rules = new List<NrptLiveRule>();
            foreach (var item in EnumerateOutput(output))
            {
                var name = GetString(item, "Name");
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                rules.Add(new NrptLiveRule(
                    name,
                    GetFirstString(item, "Namespace") ?? "",
                    GetStrings(item, "NameServers"),
                    GetString(item, "DisplayName"),
                    GetString(item, "Comment")));
            }

            return rules;
        }
        catch (ManagementException exception)
        {
            throw new NrptConfigurationException(
                $"The DnsClient WMI provider could not list NRPT rules: {exception.Message}",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new NrptConfigurationException(
                $"Listing NRPT rules requires administrator privilege: {exception.Message}",
                exception);
        }
    }

    public string AddRule(NrptRuleSpec rule)
    {
        try
        {
            using var managementClass = CreateClass();
            using var input = managementClass.GetMethodParameters("Add");
            input["Namespace"] = new[] { rule.Namespace };
            input["NameServers"] = rule.NameServers.Count == 0
                ? null
                : rule.NameServers.Select(server => server.ToString()).ToArray();
            input["DisplayName"] = rule.DisplayName;
            input["Comment"] = rule.Comment;
            input["NameEncoding"] = "Disable";
            input["DnsSecEnable"] = false;
            input["DnsSecValidationRequired"] = false;
            input["DnsSecIPsecRequired"] = false;
            input["DAEnable"] = false;
            input["DAIPsecRequired"] = false;
            input["PassThru"] = true;

            using var output = managementClass.InvokeMethod("Add", input, null);
            EnsureSuccess(output, "Add");

            var created = EnumerateOutput(output).FirstOrDefault();
            var name = created is null ? null : GetString(created, "Name");
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new NrptConfigurationException(
                    $"The DnsClient WMI provider added namespace '{rule.Namespace}' " +
                    "but did not return the new rule name.");
            }

            return name;
        }
        catch (ManagementException exception)
        {
            throw new NrptConfigurationException(
                $"Adding the NRPT rule for '{rule.Namespace}' failed: {exception.Message}",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new NrptConfigurationException(
                $"Adding an NRPT rule requires administrator privilege: {exception.Message}",
                exception);
        }
    }

    public void RemoveRule(string name)
    {
        try
        {
            using var managementClass = CreateClass();
            using var input = managementClass.GetMethodParameters("Remove");
            input["Name"] = name;
            input["Force"] = true;
            input["PassThru"] = false;

            using var output = managementClass.InvokeMethod("Remove", input, null);
            EnsureSuccess(output, "Remove");
        }
        catch (ManagementException exception)
        {
            throw new NrptConfigurationException(
                $"Removing NRPT rule '{name}' failed: {exception.Message}",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new NrptConfigurationException(
                $"Removing an NRPT rule requires administrator privilege: {exception.Message}",
                exception);
        }
    }

    private static ManagementClass CreateClass()
    {
        var scope = new ManagementScope(ScopePath);
        scope.Connect();
        return new ManagementClass(scope, new ManagementPath(ClassName), null);
    }

    private static void EnsureSuccess(ManagementBaseObject output, string operation)
    {
        var raw = output["ReturnValue"];
        var code = raw is null
            ? 0u
            : Convert.ToUInt32(raw, CultureInfo.InvariantCulture);

        if (code != 0)
        {
            throw new NrptConfigurationException(
                $"DnsClient WMI {operation} returned Win32 code {code}.");
        }
    }

    private static IEnumerable<ManagementBaseObject> EnumerateOutput(ManagementBaseObject output)
    {
        var value = output["cmdletOutput"];
        return value switch
        {
            ManagementBaseObject single => [single],
            ManagementBaseObject[] many => many,
            null => [],
            _ => []
        };
    }

    private static string? GetString(ManagementBaseObject item, string property)
        => item.Properties[property]?.Value?.ToString();

    private static string? GetFirstString(ManagementBaseObject item, string property)
    {
        var value = item.Properties[property]?.Value;
        return value switch
        {
            string single => single,
            string[] many => many.FirstOrDefault(),
            _ => null
        };
    }

    private static IReadOnlyList<string> GetStrings(ManagementBaseObject item, string property)
    {
        var value = item.Properties[property]?.Value;
        return value switch
        {
            string single => [single],
            string[] many => many,
            _ => []
        };
    }
}
