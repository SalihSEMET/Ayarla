import { ApiError } from '@/services/api/api-client';

import { shouldRetryQuery } from '../query-client';

describe('shouldRetryQuery', () => {
  it.each([400, 401, 403, 404, 409, 422])(
    'does not retry deterministic HTTP %s responses',
    (status) => {
      expect(shouldRetryQuery(0, new ApiError(status, 'request failed'))).toBe(
        false,
      );
    },
  );

  it.each([0, 408, 429, 500, 503])(
    'retries transient status %s at most twice',
    (status) => {
      const error = new ApiError(status, 'transient');
      expect(shouldRetryQuery(0, error)).toBe(true);
      expect(shouldRetryQuery(1, error)).toBe(true);
      expect(shouldRetryQuery(2, error)).toBe(false);
    },
  );
});
