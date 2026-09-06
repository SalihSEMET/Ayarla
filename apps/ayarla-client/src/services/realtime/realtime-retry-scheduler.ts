export type RealtimeRetryScheduler = {
  delay: (delayMilliseconds: number, signal: AbortSignal) => Promise<void>;
  now: () => number;
};

class RealtimeRetryCancelledError extends Error {
  constructor() {
    super('Realtime retry was cancelled.');
    this.name = 'RealtimeRetryCancelledError';
  }
}

export const realtimeRetryScheduler: RealtimeRetryScheduler = {
  delay: (delayMilliseconds, signal) =>
    new Promise<void>((resolve, reject) => {
      if (signal.aborted) {
        reject(new RealtimeRetryCancelledError());
        return;
      }

      const onAbort = () => {
        clearTimeout(timeout);
        reject(new RealtimeRetryCancelledError());
      };
      const timeout = setTimeout(() => {
        signal.removeEventListener('abort', onAbort);
        resolve();
      }, delayMilliseconds);

      signal.addEventListener('abort', onAbort, { once: true });
    }),
  now: Date.now,
};
