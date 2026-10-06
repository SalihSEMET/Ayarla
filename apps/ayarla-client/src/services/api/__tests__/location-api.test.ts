import { apiRequest } from '../api-client';
import { locationApi } from '../location-api';

jest.mock('../api-client', () => ({ apiRequest: jest.fn() }));

const apiRequestMock = jest.mocked(apiRequest);

describe('business location verification API', () => {
  beforeEach(() => apiRequestMock.mockReset());
  it('propagates cancellation through all address catalog levels', async () => {
    const signal = new AbortController().signal;
    await locationApi.getProvinces(signal);
    await locationApi.getDistricts(34, signal);
    await locationApi.getNeighborhoods(100, signal);
    expect(apiRequestMock).toHaveBeenNthCalledWith(1, '/api/locations/provinces', { signal });
    expect(apiRequestMock).toHaveBeenNthCalledWith(2, '/api/locations/provinces/34/districts', { signal });
    expect(apiRequestMock).toHaveBeenNthCalledWith(3, '/api/locations/districts/100/neighborhoods', { signal });
  });

  it('passes cancellation and the original address to the verification endpoint', async () => {
    const signal = new AbortController().signal;
    const request = {
      applicationId: '55a8a4b1-61e5-46f3-9f6e-b7f24e6a8e40',
      ownerEmail: 'owner@example.test',
      addressDetail: 'No 10',
      deviceAccuracyMeters: 12,
      deviceLatitude: 41.0082,
      deviceLongitude: 28.9784,
      districtId: 100,
      neighborhoodId: 200,
      provinceId: 34,
      street: 'Örnek Sokak',
    };
    const verification = { verificationToken: 'verified-token' };
    apiRequestMock.mockResolvedValue(verification);

    await expect(locationApi.verifyBusiness(request, signal)).resolves.toBe(verification);

    expect(apiRequestMock).toHaveBeenCalledWith('/api/locations/verify-business', {
      body: request,
      method: 'POST',
      signal,
    });
  });
});
