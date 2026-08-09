using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Tasklist.App.Services.Sync;

public static class NetworkAddressService
{
    public static string GetBestLanAddress()
    {
        foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (networkInterface.OperationalStatus != OperationalStatus.Up
                || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            var address = networkInterface
                .GetIPProperties()
                .UnicastAddresses
                .Where(item => item.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(item => item.Address)
                .FirstOrDefault(IsPrivateAddress);

            if (address is not null)
            {
                return address.ToString();
            }
        }

        return IPAddress.Loopback.ToString();
    }

    private static bool IsPrivateAddress(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10
            || bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31
            || bytes[0] == 192 && bytes[1] == 168;
    }
}
