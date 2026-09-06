import { CappedExponentialRetryPolicy } from '../capped-exponential-retry-policy';

const retryReason = new Error('connection failed');

function context(previousRetryCount: number, elapsedMilliseconds = 0) {
  return { elapsedMilliseconds, previousRetryCount, retryReason };
}

describe('CappedExponentialRetryPolicy', () => {
  it('applies full jitter to exponentially increasing capped delays', () => {
    const policy = new CappedExponentialRetryPolicy({
      baseDelayMilliseconds: 100,
      maxDelayMilliseconds: 250,
      maxElapsedMilliseconds: 10_000,
      maxRetryAttempts: 5,
      random: () => 0.5,
    });

    expect(policy.nextRetryDelayInMilliseconds(context(0))).toBe(50);
    expect(policy.nextRetryDelayInMilliseconds(context(1))).toBe(100);
    expect(policy.nextRetryDelayInMilliseconds(context(2))).toBe(125);
    expect(policy.nextRetryDelayInMilliseconds(context(3))).toBe(125);
  });

  it('stops after the retry-attempt budget is exhausted', () => {
    const policy = new CappedExponentialRetryPolicy({
      maxRetryAttempts: 2,
      random: () => 1,
    });

    expect(policy.nextRetryDelayInMilliseconds(context(0))).toBe(1_000);
    expect(policy.nextRetryDelayInMilliseconds(context(1))).toBe(2_000);
    expect(policy.nextRetryDelayInMilliseconds(context(2))).toBeNull();
  });

  it('clips a delay to the remaining elapsed-time budget and then stops', () => {
    const policy = new CappedExponentialRetryPolicy({
      baseDelayMilliseconds: 1_000,
      maxDelayMilliseconds: 5_000,
      maxElapsedMilliseconds: 1_500,
      maxRetryAttempts: 5,
      random: () => 1,
    });

    expect(policy.nextRetryDelayInMilliseconds(context(1, 1_250))).toBe(250);
    expect(policy.nextRetryDelayInMilliseconds(context(1, 1_500))).toBeNull();
  });

  it('clamps injected random values without producing invalid delays', () => {
    const belowRange = new CappedExponentialRetryPolicy({ random: () => -1 });
    const aboveRange = new CappedExponentialRetryPolicy({ random: () => 4 });
    const notFinite = new CappedExponentialRetryPolicy({ random: () => NaN });

    expect(belowRange.nextRetryDelayInMilliseconds(context(0))).toBe(0);
    expect(aboveRange.nextRetryDelayInMilliseconds(context(0))).toBe(1_000);
    expect(notFinite.nextRetryDelayInMilliseconds(context(0))).toBe(0);
  });

  it('rejects invalid policy bounds', () => {
    expect(
      () =>
        new CappedExponentialRetryPolicy({
          baseDelayMilliseconds: 2_000,
          maxDelayMilliseconds: 1_000,
        }),
    ).toThrow(RangeError);
    expect(
      () => new CappedExponentialRetryPolicy({ maxRetryAttempts: -1 }),
    ).toThrow(RangeError);
  });
});
