using Ayarla.Application.Models.BusinessLocation;

namespace Ayarla.Application.Interfaces.Services;

public interface IAddressGeocoder
{
    Task<GeocodedAddressPoint> GeocodeAsync(
        CanonicalBusinessAddress address,
        string street,
        string addressDetail,
        CancellationToken cancellationToken = default);
}
