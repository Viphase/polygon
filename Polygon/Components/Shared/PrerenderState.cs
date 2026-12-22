using System.Text.Json;

namespace Polygon.Components.Shared;

internal static class PrerenderState
{
    // Encrypted state returns in the initial SignalR message alongside component
    // descriptors. Leave room for base64 expansion, protection and route data.
    public static T? IfSmall<T>(T? value) where T : class =>
        value != null && JsonSerializer.SerializeToUtf8Bytes(value).Length <= 10_000 ? value : null;
}
