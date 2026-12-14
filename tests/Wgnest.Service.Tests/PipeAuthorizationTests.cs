using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Extensions.Logging.Abstractions;
using Wgnest.Service.Security;
using Xunit;
using Xunit.Abstractions;

namespace Wgnest.Service.Tests;

public sealed class PipeAuthorizationTests
{
    private const int AuthenticatedUsersMask = 0x12019F;
    private const int WriteDac = 0x00040000;
    private const int WriteOwner = 0x00080000;
    private const string ClientExecutable = "Wgnest.Service.Tests.Client.exe";

    private readonly ITestOutputHelper _output;

    public PipeAuthorizationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task ClientFromAllowedPathCanCallGetStatus()
    {
        var root = CreateTestDirectory();
        try
        {
            var allowedDirectory = Path.Combine(root, "allowed");
            CopyTestClient(allowedDirectory);

            await using var host = await ServiceTestHost.StartAsync(allowedDirectory);
            var result = await RunClientAsync(
                Path.Combine(allowedDirectory, ClientExecutable),
                allowedDirectory,
                host.PipeName);

            _output.WriteLine(result.CombinedOutput);
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("RpcStatusCode=OK", result.StandardOutput);
            Assert.Contains("ServiceRunning=True", result.StandardOutput);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task ClientOutsideAllowedPathIsRejectedWithUnauthenticated()
    {
        var root = CreateTestDirectory();
        try
        {
            var allowedDirectory = Path.Combine(root, "allowed");
            var deniedDirectory = Path.Combine(root, "denied");
            CopyTestClient(allowedDirectory);
            CopyTestClient(deniedDirectory);

            await using var host = await ServiceTestHost.StartAsync(allowedDirectory);
            var result = await RunClientAsync(
                Path.Combine(deniedDirectory, ClientExecutable),
                deniedDirectory,
                host.PipeName);

            _output.WriteLine(result.CombinedOutput);
            Assert.Equal(ClientProcessAuthorizer.UnauthenticatedExitCode, result.ExitCode);
            Assert.Contains("RpcStatusCode=Unauthenticated", result.StandardOutput);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task LivePipeDaclGrantsAuthenticatedUsersWithoutWriteDacOrWriteOwner()
    {
        var root = CreateTestDirectory();
        try
        {
            var allowedDirectory = Path.Combine(root, "allowed");
            CopyTestClient(allowedDirectory);

            await using var host = await ServiceTestHost.StartAsync(allowedDirectory);
            var sddl = PipeSecurityInspector.ReadPipeSddl(host.PipeName);
            _output.WriteLine($"Live pipe SDDL: {sddl}");

            var authenticatedUsers = new SecurityIdentifier(
                WellKnownSidType.AuthenticatedUserSid,
                null);
            var descriptor = new RawSecurityDescriptor(sddl);
            var ace = descriptor.DiscretionaryAcl!
                .Cast<GenericAce>()
                .OfType<CommonAce>()
                .SingleOrDefault(candidate =>
                    candidate.AceType == AceType.AccessAllowed
                    && candidate.SecurityIdentifier.Equals(authenticatedUsers));

            Assert.NotNull(ace);
            Assert.Equal(AuthenticatedUsersMask, ace!.AccessMask);
            Assert.Equal(0, ace.AccessMask & WriteDac);
            Assert.Equal(0, ace.AccessMask & WriteOwner);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public void ExistingPipeOwnedByNonAdministratorIsRejected()
    {
        var pipeName = $"Wgnest-Test-Hijack-{Guid.NewGuid():N}";
        using var pipe = new System.IO.Pipes.NamedPipeServerStream(
            pipeName,
            System.IO.Pipes.PipeDirection.InOut,
            1,
            System.IO.Pipes.PipeTransmissionMode.Byte,
            System.IO.Pipes.PipeOptions.Asynchronous);

        var exception = Assert.Throws<InvalidOperationException>(
            () => PipeHijackGuard.EnsureSafeToBind(pipeName, NullLogger.Instance));

        _output.WriteLine(exception.Message);
        Assert.Contains("owned by", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static string CreateTestDirectory()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "Wgnest.Service.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void CopyTestClient(string destinationDirectory)
    {
        var sourceDirectory = Path.Combine(AppContext.BaseDirectory, "testclient");
        Assert.True(
            Directory.Exists(sourceDirectory),
            $"Test client output was not copied to '{sourceDirectory}'.");

        foreach (var source in Directory.EnumerateFiles(
                     sourceDirectory,
                     "*",
                     SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceDirectory, source);
            var destination = Path.Combine(destinationDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, overwrite: true);
        }
    }

    private static async Task<ClientRunResult> RunClientAsync(
        string executablePath,
        string workingDirectory,
        string pipeName)
    {
        Assert.True(File.Exists(executablePath), $"Client executable not found: {executablePath}");

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = $"--pipe \"{pipeName}\"",
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        Assert.True(process.Start());
        var standardOutputTask = process.StandardOutput.ReadToEndAsync();
        var standardErrorTask = process.StandardError.ReadToEndAsync();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"Client '{executablePath}' did not exit within 30 seconds.");
        }

        var standardOutput = await standardOutputTask;
        var standardError = await standardErrorTask;
        return new ClientRunResult(
            process.ExitCode,
            standardOutput,
            standardError);
    }

    private static void DeleteDirectory(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed record ClientRunResult(
        int ExitCode,
        string StandardOutput,
        string StandardError)
    {
        public string CombinedOutput => StandardOutput + StandardError;
    }
}
