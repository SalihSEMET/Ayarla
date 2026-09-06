import type { IRetryPolicy, RetryContext } from '@microsoft/signalr';

export type CappedExponentialRetryPolicyOptions = {
  baseDelayMilliseconds?: number;
  maxDelayMilliseconds?: number;
  maxElapsedMilliseconds?: number;
  maxRetryAttempts?: number;
  random?: () => number;
};

const defaults = {
  baseDelayMilliseconds: 1_000,
  maxDelayMilliseconds: 30_000,
  maxElapsedMilliseconds: 2 * 60_000,
  maxRetryAttempts: 6,
} as const;

/**
 * A bounded SignalR retry policy using full jitter.
 *
 * `maxRetryAttempts` counts retries after the failed connection attempt. A
 * value of six therefore permits the original attempt plus six retries.
 */
export class CappedExponentialRetryPolicy implements IRetryPolicy {
  private readonly baseDelayMilliseconds: number;
  private readonly maxDelayMilliseconds: number;
  private readonly maxElapsedMilliseconds: number;
  private readonly maxRetryAttempts: number;
  private readonly random: () => number;

  constructor(options: CappedExponentialRetryPolicyOptions = {}) {
    this.baseDelayMilliseconds =
      options.baseDelayMilliseconds ?? defaults.baseDelayMilliseconds;
    this.maxDelayMilliseconds =
      options.maxDelayMilliseconds ?? defaults.maxDelayMilliseconds;
    this.maxElapsedMilliseconds =
      options.maxElapsedMilliseconds ?? defaults.maxElapsedMilliseconds;
    this.maxRetryAttempts = options.maxRetryAttempts ?? defaults.maxRetryAttempts;
    this.random = options.random ?? Math.random;

    assertNonNegativeInteger(
      this.baseDelayMilliseconds,
      'baseDelayMilliseconds',
    );
    assertNonNegativeInteger(this.maxDelayMilliseconds, 'maxDelayMilliseconds');
    assertNonNegativeInteger(
      this.maxElapsedMilliseconds,
      'maxElapsedMilliseconds',
    );
    assertNonNegativeInteger(this.maxRetryAttempts, 'maxRetryAttempts');

    if (this.maxDelayMilliseconds < this.baseDelayMilliseconds) {
      throw new RangeError(
        'maxDelayMilliseconds must be greater than or equal to baseDelayMilliseconds.',
      );
    }
  }

  nextRetryDelayInMilliseconds(context: RetryContext): number | null {
    if (
      context.previousRetryCount >= this.maxRetryAttempts ||
      context.elapsedMilliseconds >= this.maxElapsedMilliseconds
    ) {
      return null;
    }

    const exponentialDelay = Math.min(
      this.maxDelayMilliseconds,
      this.baseDelayMilliseconds * 2 ** context.previousRetryCount,
    );
    const fullJitterDelay = Math.floor(exponentialDelay * normalizeRandom(this.random()));
    const remainingElapsedBudget =
      this.maxElapsedMilliseconds - context.elapsedMilliseconds;

    return Math.min(fullJitterDelay, remainingElapsedBudget);
  }
}

function assertNonNegativeInteger(value: number, name: string) {
  if (!Number.isSafeInteger(value) || value < 0) {
    throw new RangeError(`${name} must be a non-negative safe integer.`);
  }
}

function normalizeRandom(value: number) {
  if (!Number.isFinite(value)) return 0;
  return Math.min(1, Math.max(0, value));
}
