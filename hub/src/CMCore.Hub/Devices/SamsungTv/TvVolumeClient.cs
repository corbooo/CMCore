using System.Text;
using System.Xml.Linq;

namespace CMCore.Hub.Devices.SamsungTv;

public sealed class TvVolumeClient(SamsungTvOptions options)
{
    private const string Service = "urn:schemas-upnp-org:service:RenderingControl:1";
    private static readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };

    public async Task<int> GetAsync(string host, CancellationToken cancellationToken = default)
    {
        var response = await RequestAsync(host, "GetVolume", "", cancellationToken);
        var value = response.Descendants().FirstOrDefault(e => e.Name.LocalName == "CurrentVolume")?.Value;
        return int.TryParse(value, out var volume) && volume is >= 0 and <= 100 ? volume : throw new InvalidOperationException("Invalid TV volume response.");
    }

    public async Task SetAsync(string host, int volume)
    {
        if (volume is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(volume));
        await RequestAsync(host, "SetVolume", $"<DesiredVolume>{volume}</DesiredVolume>", CancellationToken.None);
    }

    private async Task<XDocument> RequestAsync(string host, string action, string arguments, CancellationToken cancellationToken)
    {
        if (!options.IsConfigured) throw new InvalidOperationException("Configure the TV host first.");
        var body = $"""
            <?xml version="1.0"?>
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/">
                <s:Body>
                    <u:{action} xmlns:u="{Service}">
                        <InstanceID>0</InstanceID><Channel>Master</Channel>{arguments}
                    </u:{action}>
                </s:Body>
            </s:Envelope>
            """;

        using var request = new HttpRequestMessage(HttpMethod.Post, new UriBuilder("http", host, 9197, "/upnp/control/RenderingControl1").Uri);
        request.Headers.TryAddWithoutValidation("SOAPACTION", $"\"{Service}#{action}\"");
        request.Content = new StringContent(body, Encoding.UTF8, "text/xml");
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            return XDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        }
        catch (HttpRequestException) { throw new InvalidOperationException("TV volume service unavailable."); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { throw new InvalidOperationException("TV volume request timed out."); }
        catch (System.Xml.XmlException) { throw new InvalidOperationException("Invalid TV volume response."); }
    }
}
