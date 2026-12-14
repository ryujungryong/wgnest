using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Wgnest.Tunnel;

public sealed class WindowsAdapterAddressConfigurator
    : IAdapterAddressConfigurator
{
    public async Task ApplyAsync(
        string adapterName,
        IReadOnlyList<string> addresses,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adapterName);
        ArgumentNullException.ThrowIfNull(addresses);

        var hasIpv4Address = false;
        foreach (var addressText in addresses)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var parsed = WireGuardAllowedIpParser.Parse(
                addressText,
                "Address");
            var address = new IPAddress(
                WireGuardAllowedIpParser.GetAddressBytes(parsed));

            if (address.AddressFamily == AddressFamily.InterNetwork)
            {
                var operation = hasIpv4Address
                    ? "netsh interface ipv4 add address"
                    : "netsh interface ipv4 set address";
                var arguments = new List<string>
                {
                    "interface",
                    "ipv4",
                    hasIpv4Address ? "add" : "set",
                    "address",
                    $"name=\"{adapterName}\""
                };

                if (!hasIpv4Address)
                {
                    arguments.Add("source=static");
                }

                arguments.Add($"address={address}");
                arguments.Add($"mask={PrefixToIpv4Mask(parsed.Cidr)}");

                if (!hasIpv4Address)
                {
                    arguments.Add("gateway=none");
                }

                await RunNetshAsync(
                    arguments,
                    operation,
                    adapterName,
                    addressText,
                    cancellationToken).ConfigureAwait(false);
                hasIpv4Address = true;
            }
            else
            {
                await RunNetshAsync(
                    [
                        "interface",
                        "ipv6",
                        "add",
                        "address",
                        $"name=\"{adapterName}\"",
                        $"address={address}/{parsed.Cidr}",
                        "store=active"
                    ],
                    "netsh interface ipv6 add address",
                    adapterName,
                    addressText,
                    cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task RunNetshAsync(
        IReadOnlyList<string> arguments,
        string operation,
        string adapterName,
        string address,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo("netsh")
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(startInfo) ??
                      throw new AdapterAddressConfigurationException(
                          operation,
                          adapterName,
                          address,
                          -1,
                          "Process.Start returned null.");
        }
        catch (Win32Exception exception)
        {
            throw new AdapterAddressConfigurationException(
                operation,
                adapterName,
                address,
                exception.NativeErrorCode,
                exception.Message,
                exception);
        }

        using (process)
        {
            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();

            try
            {
                await process.WaitForExitAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // The original cancellation remains the actionable failure.
                }

                throw;
            }

            var output = await standardOutput.ConfigureAwait(false);
            var error = await standardError.ConfigureAwait(false);
            if (process.ExitCode == 0)
            {
                return;
            }

            var diagnostic = string.Join(
                " ",
                new[] { output.Trim(), error.Trim() }
                    .Where(value => value.Length > 0));

            throw new AdapterAddressConfigurationException(
                operation,
                adapterName,
                address,
                process.ExitCode,
                diagnostic);
        }
    }

    private static string PrefixToIpv4Mask(byte prefix)
    {
        var mask = prefix == 0
            ? 0u
            : uint.MaxValue << (32 - prefix);
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, mask);
        return new IPAddress(bytes).ToString();
    }
}
