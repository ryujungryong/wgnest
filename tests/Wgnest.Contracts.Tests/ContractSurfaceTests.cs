using System.Reflection;
using System.Runtime.Serialization;
using System.ServiceModel;
using ProtoBuf;
using Wgnest.Contracts;
using Wgnest.Contracts.Transport;
using Xunit;

namespace Wgnest.Contracts.Tests;

public sealed class ContractSurfaceTests
{
    [Fact]
    public void ControllersDeclareCodeFirstGrpcMethods()
    {
        Assert.Equal(
            ["ConnectAsync", "DisconnectAsync", "SubscribeStateAsync"],
            MethodNames<IVpnController>());

        Assert.Equal(
            ["GetStatusAsync", "SetKillSwitchAsync"],
            MethodNames<IServiceController>());

        Assert.NotNull(typeof(IVpnController).GetCustomAttribute<ServiceContractAttribute>());
        Assert.NotNull(typeof(IServiceController).GetCustomAttribute<ServiceContractAttribute>());
    }

    [Fact]
    public void DtoMembersUseUniquePositiveDataOrders()
    {
        var dtoTypes = new[]
        {
            typeof(ConnectRequest),
            typeof(ConnectReply),
            typeof(VpnState),
            typeof(ServiceStatus),
            typeof(SetKillSwitchRequest)
        };

        foreach (var type in dtoTypes)
        {
            Assert.NotNull(type.GetCustomAttribute<DataContractAttribute>());

            var orders = type.GetProperties()
                .Select(property => property.GetCustomAttribute<DataMemberAttribute>())
                .Select(attribute =>
                {
                    Assert.NotNull(attribute);
                    Assert.True(attribute.Order > 0);
                    return attribute.Order;
                })
                .ToArray();

            Assert.Equal(
                Enumerable.Range(1, orders.Length),
                orders.Order());
        }
    }

    [Fact]
    public void DataContractsRoundTripThroughProtobufNet()
    {
        var original = new ConnectReply
        {
            Accepted = true,
            Message = "contract round-trip",
            State = new VpnState
            {
                Status = VpnConnectionStatus.Connected,
                ServerEndpoint = "vpn.example.test:51820",
                TimestampUtc = new DateTime(2026, 11, 12, 9, 30, 0, DateTimeKind.Utc),
                Message = "connected"
            }
        };

        var clone = Serializer.DeepClone(original);

        Assert.True(clone.Accepted);
        Assert.Equal(original.Message, clone.Message);
        Assert.Equal(original.State.Status, clone.State.Status);
        Assert.Equal(original.State.ServerEndpoint, clone.State.ServerEndpoint);
        Assert.Equal(original.State.TimestampUtc, clone.State.TimestampUtc);
    }

    [Fact]
    public void PipeNameIsDerivedFromSharedConfiguration()
    {
        var first = PipeNameResolver.Resolve();
        var second = PipeNameResolver.Resolve();

        Assert.Equal(first, second);
        Assert.StartsWith("Wgnest-", first);
        Assert.True(Guid.TryParse(first["Wgnest-".Length..], out _));
        Assert.Equal($@"\\.\pipe\{first}", PipeNameResolver.ResolvePath());
    }

    private static string[] MethodNames<T>()
        => typeof(T)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Select(method => method.Name)
            .Order()
            .ToArray();
}
