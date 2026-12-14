using Grpc.Core;

namespace Wgnest.App.Ipc;

public static class ServiceFailureClassifier
{
    public static bool IsServiceUnavailable(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is FileNotFoundException or IOException or TimeoutException)
            {
                return true;
            }

            if (current is RpcException rpcException)
            {
                if (rpcException.StatusCode is StatusCode.Unavailable
                    or StatusCode.Cancelled
                    or StatusCode.DeadlineExceeded)
                {
                    return true;
                }

                var detail = rpcException.Status.Detail ?? "";
                if (detail.Contains("pipe", StringComparison.OrdinalIgnoreCase)
                    || detail.Contains("timed out", StringComparison.OrdinalIgnoreCase)
                    || detail.Contains("connect", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
