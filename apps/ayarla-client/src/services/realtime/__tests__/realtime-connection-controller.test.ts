import { CappedExponentialRetryPolicy } from '../capped-exponential-retry-policy';
import {
  RealtimeConnectionController,
  type RealtimeConnectionLogger,
} from '../realtime-connection-controller';
import type {
  RealtimeEnvironment,
  RealtimeEnvironmentSnapshot,
} from '../realtime-environment';
import type { RealtimeRetryScheduler } from '../realtime-retry-scheduler';

type Deferred = {
  promise: Promise<void>;
  resolve: () => void;
};

function deferred(): Deferred {
  let resolve: () => void = () => undefined;
  const promise = new Promise<void>((next) => {
    resolve = () => next();
  });
  return { promise, resolve };
}

class FakeEnvironment implements RealtimeEnvironment {
  private readonly listeners = new Set<() => void>();
  private snapshot: RealtimeEnvironmentSnapshot;

  constructor(snapshot: RealtimeEnvironmentSnapshot = { foreground: true, online: true }) {
    this.snapshot = snapshot;
  }

  readonly getSnapshot = () => this.snapshot;

  readonly subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  setSnapshot(snapshot: RealtimeEnvironmentSnapshot) {
    this.snapshot = snapshot;
    this.listeners.forEach((listener) => listener());
  }
}

class FakeConnection {
  private closeCallback: ((error?: Error) => void) | null = null;
  private reconnectedCallback: (() => void) | null = null;
  private reconnectingCallback: ((error?: Error) => void) | null = null;
  private readonly startResults: (() => Promise<void>)[] = [];
  private readonly stopResults: (() => Promise<void>)[] = [];

  readonly start = jest.fn(() =>
    (this.startResults.shift() ?? (() => Promise.resolve()))(),
  );
  readonly stop = jest.fn(() =>
    (this.stopResults.shift() ?? (() => Promise.resolve()))(),
  );

  onclose(callback: (error?: Error) => void) {
    this.closeCallback = callback;
  }

  onreconnected(callback: () => void) {
    this.reconnectedCallback = callback;
  }

  onreconnecting(callback: (error?: Error) => void) {
    this.reconnectingCallback = callback;
  }

  queueFailure(error = new Error('connection failed')) {
    this.startResults.push(() => Promise.reject(error));
  }

  queuePending(result: Deferred) {
    this.startResults.push(() => result.promise);
  }

  queuePendingStop(result: Deferred) {
    this.stopResults.push(() => result.promise);
  }

  emitClose(error?: Error) {
    this.closeCallback?.(error);
  }

  emitReconnected() {
    this.reconnectedCallback?.();
  }

  emitReconnecting(error?: Error) {
    this.reconnectingCallback?.(error);
  }
}

function createScheduler(): RealtimeRetryScheduler {
  return {
    delay: (delayMilliseconds, signal) =>
      new Promise<void>((resolve, reject) => {
        if (signal.aborted) {
          reject(new Error('cancelled'));
          return;
        }

        const onAbort = () => {
          clearTimeout(timeout);
          reject(new Error('cancelled'));
        };
        const timeout = setTimeout(() => {
          signal.removeEventListener('abort', onAbort);
          resolve();
        }, delayMilliseconds);
        signal.addEventListener('abort', onAbort, { once: true });
      }),
    now: () => Date.now(),
  };
}

function createHarness(
  connection = new FakeConnection(),
  environment = new FakeEnvironment(),
  onConnected?: jest.Mock<Promise<void>, [string]>,
) {
  const logger: RealtimeConnectionLogger = { warn: jest.fn() };
  const onExhausted = jest.fn();
  const controller = new RealtimeConnectionController({
    connection,
    connectionName: 'chat',
    environment,
    initialRetryPolicy: new CappedExponentialRetryPolicy({
      baseDelayMilliseconds: 100,
      maxDelayMilliseconds: 1_000,
      maxElapsedMilliseconds: 10_000,
      maxRetryAttempts: 2,
      random: () => 1,
    }),
    logger,
    onConnected,
    onExhausted,
    scheduler: createScheduler(),
  });
  return { connection, controller, environment, logger, onExhausted };
}

async function flushPromises() {
  for (let index = 0; index < 10; index += 1) {
    await Promise.resolve();
  }
}

describe('RealtimeConnectionController', () => {
  beforeEach(() => {
    jest.useFakeTimers();
    jest.setSystemTime(0);
  });

  afterEach(() => {
    jest.useRealTimers();
  });

  it('retries a failed initial start with capped policy delays', async () => {
    const connection = new FakeConnection();
    connection.queueFailure();
    connection.queueFailure();
    const { controller, logger, onExhausted } = createHarness(connection);

    controller.start();
    await flushPromises();
    expect(connection.start).toHaveBeenCalledTimes(1);
    expect(controller.getSnapshot()).toMatchObject({
      attempt: 2,
      nextRetryAtMilliseconds: 100,
      phase: 'connecting',
    });

    await jest.advanceTimersByTimeAsync(100);
    await flushPromises();
    expect(connection.start).toHaveBeenCalledTimes(2);
    expect(controller.getSnapshot().nextRetryAtMilliseconds).toBe(300);

    await jest.advanceTimersByTimeAsync(200);
    await flushPromises();
    expect(connection.start).toHaveBeenCalledTimes(3);
    expect(controller.getSnapshot()).toEqual({
      attempt: null,
      failure: null,
      nextRetryAtMilliseconds: null,
      phase: 'connected',
    });
    expect(logger.warn).not.toHaveBeenCalled();
    expect(onExhausted).not.toHaveBeenCalled();
  });

  it('does not become ready until post-connect recovery succeeds', async () => {
    const connection = new FakeConnection();
    const onConnected = jest
      .fn<Promise<void>, [string]>()
      .mockRejectedValueOnce(new Error('group join failed'))
      .mockResolvedValue(undefined);
    const { controller } = createHarness(
      connection,
      new FakeEnvironment(),
      onConnected,
    );

    controller.start();
    await flushPromises();

    expect(connection.start).toHaveBeenCalledTimes(1);
    expect(connection.stop).toHaveBeenCalledTimes(1);
    expect(controller.getSnapshot()).toMatchObject({
      attempt: 2,
      phase: 'connecting',
    });

    await jest.advanceTimersByTimeAsync(100);
    await flushPromises();

    expect(connection.start).toHaveBeenCalledTimes(2);
    expect(onConnected).toHaveBeenNthCalledWith(1, 'initial-start');
    expect(onConnected).toHaveBeenNthCalledWith(2, 'initial-start');
    expect(controller.getSnapshot().phase).toBe('connected');
  });

  it('reports a sanitized failure after the initial retry budget is exhausted', async () => {
    const connection = new FakeConnection();
    connection.queueFailure(new Error('access_token=top-secret'));
    connection.queueFailure(new Error('Bearer top-secret'));
    connection.queueFailure(new Error('wss://example.test?access_token=top-secret'));
    const { controller, logger, onExhausted } = createHarness(connection);

    controller.start();
    await flushPromises();
    await jest.advanceTimersByTimeAsync(100);
    await jest.advanceTimersByTimeAsync(200);
    await flushPromises();

    expect(controller.getSnapshot()).toEqual({
      attempt: 3,
      failure: { kind: 'connection', name: 'RealtimeConnectionError' },
      nextRetryAtMilliseconds: null,
      phase: 'failed',
    });
    expect(logger.warn).toHaveBeenCalledTimes(1);
    expect(onExhausted).toHaveBeenCalledTimes(1);
    expect(JSON.stringify(jest.mocked(logger.warn).mock.calls)).not.toContain(
      'top-secret',
    );
    expect(JSON.stringify(onExhausted.mock.calls)).not.toContain('top-secret');
  });

  it('cancels a scheduled initial retry when stopped', async () => {
    const connection = new FakeConnection();
    connection.queueFailure();
    const { controller } = createHarness(connection);

    controller.start();
    await flushPromises();
    await controller.stop();
    await jest.advanceTimersByTimeAsync(5_000);

    expect(connection.start).toHaveBeenCalledTimes(1);
    expect(connection.stop).toHaveBeenCalledTimes(1);
    expect(controller.getSnapshot().phase).toBe('stopped');
  });

  it('restarts after a reversible cleanup while stop is still in flight', async () => {
    const pendingStop = deferred();
    const connection = new FakeConnection();
    connection.queuePendingStop(pendingStop);
    const { controller } = createHarness(connection);

    controller.start();
    await flushPromises();
    const stopping = controller.stop();
    controller.start();
    await flushPromises();

    expect(connection.start).toHaveBeenCalledTimes(1);
    expect(controller.getSnapshot().phase).toBe('stopped');

    pendingStop.resolve();
    await stopping;
    await flushPromises();

    expect(connection.start).toHaveBeenCalledTimes(2);
    expect(controller.getSnapshot().phase).toBe('connected');
  });

  it('pauses offline and immediately restarts when the network returns', async () => {
    const { connection, controller, environment } = createHarness();

    controller.start();
    await flushPromises();
    expect(controller.getSnapshot().phase).toBe('connected');

    environment.setSnapshot({ foreground: true, online: false });
    await flushPromises();
    expect(controller.getSnapshot().phase).toBe('offline');
    expect(connection.stop).toHaveBeenCalledTimes(1);

    environment.setSnapshot({ foreground: true, online: true });
    await flushPromises();
    expect(connection.start).toHaveBeenCalledTimes(2);
    expect(controller.getSnapshot().phase).toBe('connected');
  });

  it('pauses in the background and immediately restarts when active', async () => {
    const { connection, controller, environment } = createHarness();

    controller.start();
    await flushPromises();
    environment.setSnapshot({ foreground: false, online: true });
    await flushPromises();
    expect(controller.getSnapshot().phase).toBe('background');

    environment.setSnapshot({ foreground: true, online: true });
    await flushPromises();
    expect(connection.start).toHaveBeenCalledTimes(2);
    expect(controller.getSnapshot().phase).toBe('connected');
  });

  it('exposes automatic reconnect states and supports a manual retry', async () => {
    const { connection, controller, logger, onExhausted } = createHarness();

    controller.start();
    await flushPromises();
    connection.emitReconnecting(new Error('temporary'));
    expect(controller.getSnapshot().phase).toBe('reconnecting');

    jest.setSystemTime(750);
    connection.emitClose(new Error('access_token=top-secret'));
    expect(controller.getSnapshot().phase).toBe('failed');
    expect(onExhausted).toHaveBeenCalledWith(
      expect.objectContaining({
        elapsedMilliseconds: 750,
        source: 'automatic-reconnect',
      }),
    );
    expect(JSON.stringify(jest.mocked(logger.warn).mock.calls)).not.toContain(
      'top-secret',
    );

    controller.retryNow();
    await flushPromises();
    expect(connection.start).toHaveBeenCalledTimes(2);
    expect(controller.getSnapshot().phase).toBe('connected');

    connection.emitReconnecting();
    connection.emitReconnected();
    await flushPromises();
    expect(controller.getSnapshot().phase).toBe('connected');
  });

  it('restarts when automatic reconnect recovery cannot be completed', async () => {
    const connection = new FakeConnection();
    const onConnected = jest
      .fn<Promise<void>, [string]>()
      .mockResolvedValueOnce(undefined)
      .mockRejectedValueOnce(new Error('group rejoin failed'))
      .mockResolvedValue(undefined);
    const { controller } = createHarness(
      connection,
      new FakeEnvironment(),
      onConnected,
    );

    controller.start();
    await flushPromises();
    connection.emitReconnecting();
    connection.emitReconnected();
    await flushPromises();

    expect(connection.stop).toHaveBeenCalledTimes(1);
    expect(connection.start).toHaveBeenCalledTimes(2);
    expect(onConnected).toHaveBeenNthCalledWith(2, 'automatic-reconnect');
    expect(onConnected).toHaveBeenNthCalledWith(3, 'initial-start');
    expect(controller.getSnapshot().phase).toBe('connected');
  });

  it('stops a late start completion and never restarts after disposal', async () => {
    const pending = deferred();
    const connection = new FakeConnection();
    connection.queuePending(pending);
    const { controller, environment } = createHarness(connection);

    controller.start();
    await flushPromises();
    await controller.dispose();
    pending.resolve();
    await flushPromises();

    environment.setSnapshot({ foreground: false, online: false });
    environment.setSnapshot({ foreground: true, online: true });
    controller.retryNow();
    controller.start();
    await jest.runAllTimersAsync();
    await flushPromises();

    expect(connection.start).toHaveBeenCalledTimes(1);
    expect(connection.stop).toHaveBeenCalledTimes(2);
    expect(controller.getSnapshot().phase).toBe('stopped');
  });
});
