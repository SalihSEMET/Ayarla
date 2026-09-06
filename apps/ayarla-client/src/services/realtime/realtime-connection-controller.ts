import type { HubConnection, IRetryPolicy } from '@microsoft/signalr';

import type {
  RealtimeEnvironment,
  RealtimeEnvironmentSnapshot,
} from './realtime-environment';
import {
  realtimeRetryScheduler,
  type RealtimeRetryScheduler,
} from './realtime-retry-scheduler';

export type RealtimeConnectionPhase =
  | 'background'
  | 'connected'
  | 'connecting'
  | 'failed'
  | 'offline'
  | 'reconnecting'
  | 'stopped';

export type RealtimeConnectionSource =
  | 'automatic-reconnect'
  | 'initial-start';

export type RealtimeFailureSummary = Readonly<{
  kind: 'aborted' | 'connection' | 'timeout';
  name: 'AbortError' | 'RealtimeConnectionError' | 'TimeoutError';
}>;

export type RealtimeConnectionSnapshot = Readonly<{
  attempt: number | null;
  failure: RealtimeFailureSummary | null;
  nextRetryAtMilliseconds: number | null;
  phase: RealtimeConnectionPhase;
}>;

export type RealtimeExhaustionEvent = Readonly<{
  attempts: number | null;
  connectionName: string;
  elapsedMilliseconds: number | null;
  failure: RealtimeFailureSummary;
  source: 'automatic-reconnect' | 'initial-start';
}>;

export type RealtimeConnectionLogger = {
  warn: (event: 'realtime_connection_retries_exhausted', details: RealtimeExhaustionEvent) => void;
};

export type RealtimeConnectionControllerOptions = {
  connection: Pick<
    HubConnection,
    | 'onclose'
    | 'onreconnected'
    | 'onreconnecting'
    | 'start'
    | 'stop'
  >;
  connectionName: string;
  environment: RealtimeEnvironment;
  initialRetryPolicy: IRetryPolicy;
  logger?: RealtimeConnectionLogger;
  onConnected?: (source: RealtimeConnectionSource) => Promise<void> | void;
  onExhausted?: (event: RealtimeExhaustionEvent) => void;
  scheduler?: RealtimeRetryScheduler;
};

const stoppedSnapshot: RealtimeConnectionSnapshot = {
  attempt: null,
  failure: null,
  nextRetryAtMilliseconds: null,
  phase: 'stopped',
};

const defaultLogger: RealtimeConnectionLogger = {
  warn: (_event, details) => {
    // The event contains only an allow-listed error category; raw SignalR
    // errors, URLs and access tokens are deliberately excluded.
    console.warn('Realtime connection retries exhausted.', details);
  },
};

/**
 * Coordinates the initial SignalR start and foreground/network lifecycle.
 * SignalR's built-in automatic reconnect remains responsible for an
 * established connection; this controller makes the otherwise-uncovered
 * initial start retryable and restarts a paused connection on resume.
 */
export class RealtimeConnectionController {
  private readonly connection: RealtimeConnectionControllerOptions['connection'];
  private readonly connectionName: string;
  private readonly environment: RealtimeEnvironment;
  private readonly initialRetryPolicy: IRetryPolicy;
  private readonly logger: RealtimeConnectionLogger;
  private readonly onConnected?: RealtimeConnectionControllerOptions['onConnected'];
  private readonly onExhausted?: (event: RealtimeExhaustionEvent) => void;
  private readonly scheduler: RealtimeRetryScheduler;
  private readonly listeners = new Set<() => void>();

  private cycleAbortController: AbortController | null = null;
  private cycleVersion = 0;
  private desired = false;
  private disposed = false;
  private environmentSnapshot: RealtimeEnvironmentSnapshot;
  private reconnectStartedAtMilliseconds: number | null = null;
  private snapshot: RealtimeConnectionSnapshot = stoppedSnapshot;
  private stopPromise: Promise<void> | null = null;
  private suppressClose = true;
  private unsubscribeEnvironment: (() => void) | null = null;

  constructor(options: RealtimeConnectionControllerOptions) {
    this.connection = options.connection;
    this.connectionName = options.connectionName;
    this.environment = options.environment;
    this.environmentSnapshot = options.environment.getSnapshot();
    this.initialRetryPolicy = options.initialRetryPolicy;
    this.logger = options.logger ?? defaultLogger;
    this.onConnected = options.onConnected;
    this.onExhausted = options.onExhausted;
    this.scheduler = options.scheduler ?? realtimeRetryScheduler;

    this.connection.onreconnecting((error) => this.handleReconnecting(error));
    this.connection.onreconnected(() => this.handleReconnected());
    this.connection.onclose((error) => this.handleClosed(error));
  }

  readonly getSnapshot = () => this.snapshot;

  readonly subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  start() {
    if (this.disposed || this.desired) return;

    this.desired = true;
    this.environmentSnapshot = this.environment.getSnapshot();
    this.unsubscribeEnvironment = this.environment.subscribe(
      this.handleEnvironmentChange,
    );

    const blockedPhase = getBlockedPhase(this.environmentSnapshot);
    if (blockedPhase) {
      this.updateSnapshot({ ...stoppedSnapshot, phase: blockedPhase });
      return;
    }

    if (this.stopPromise) {
      const version = ++this.cycleVersion;
      void this.stopPromise.then(() => {
        if (
          version === this.cycleVersion &&
          this.canConnect() &&
          !getBlockedPhase(this.environmentSnapshot)
        ) {
          this.launchStartCycle();
        }
      });
      return;
    }

    this.launchStartCycle();
  }

  async stop() {
    if (this.disposed && !this.desired) return;

    this.desired = false;
    this.unsubscribeEnvironment?.();
    this.unsubscribeEnvironment = null;
    this.cancelStartCycle();
    this.suppressClose = true;
    this.updateSnapshot(stoppedSnapshot);
    await this.stopConnection();
  }

  readonly retryNow = () => {
    if (this.disposed || !this.desired) return;

    const blockedPhase = getBlockedPhase(this.environmentSnapshot);
    if (blockedPhase) {
      this.updateSnapshot({ ...stoppedSnapshot, phase: blockedPhase });
      return;
    }

    void this.restartImmediately();
  };

  async dispose() {
    if (this.disposed) return;

    this.disposed = true;
    this.desired = false;
    this.unsubscribeEnvironment?.();
    this.unsubscribeEnvironment = null;
    this.cancelStartCycle();
    this.suppressClose = true;
    this.updateSnapshot(stoppedSnapshot);
    await this.stopConnection();
  }

  private readonly handleEnvironmentChange = () => {
    const previous = this.environmentSnapshot;
    this.environmentSnapshot = this.environment.getSnapshot();
    if (!this.desired || this.disposed) return;

    const blockedPhase = getBlockedPhase(this.environmentSnapshot);
    if (blockedPhase) {
      this.cancelStartCycle();
      this.suppressClose = true;
      this.updateSnapshot({ ...stoppedSnapshot, phase: blockedPhase });
      void this.stopConnection();
      return;
    }

    if (getBlockedPhase(previous)) {
      void this.restartImmediately();
    }
  };

  private async restartImmediately() {
    const restartVersion = this.cancelStartCycle();
    this.suppressClose = true;
    await this.stopConnection();

    if (
      restartVersion !== this.cycleVersion ||
      !this.canConnect() ||
      getBlockedPhase(this.environmentSnapshot)
    ) {
      return;
    }

    this.launchStartCycle();
  }

  private launchStartCycle() {
    if (!this.canConnect() || getBlockedPhase(this.environmentSnapshot)) return;

    const version = ++this.cycleVersion;
    const abortController = new AbortController();
    this.cycleAbortController = abortController;
    void this.runStartCycle(version, abortController.signal);
  }

  private async runStartCycle(version: number, signal: AbortSignal) {
    const startedAtMilliseconds = this.scheduler.now();
    let failedAttempts = 0;

    while (this.isCurrentCycle(version, signal)) {
      let transportStarted = false;
      this.suppressClose = false;
      this.updateSnapshot({
        attempt: failedAttempts + 1,
        failure: null,
        nextRetryAtMilliseconds: null,
        phase: 'connecting',
      });

      try {
        await this.connection.start();
        transportStarted = true;
        await this.onConnected?.('initial-start');
        if (!this.isCurrentCycle(version, signal)) {
          this.suppressClose = true;
          await this.stopConnection();
          return;
        }

        this.cycleAbortController = null;
        this.updateSnapshot({
          attempt: null,
          failure: null,
          nextRetryAtMilliseconds: null,
          phase: 'connected',
        });
        return;
      } catch (error) {
        if (!this.isCurrentCycle(version, signal)) return;

        // A consumer may reject post-connect recovery (for example, a chat
        // group rejoin). Return SignalR to Disconnected before retrying so a
        // successful transport start is never mistaken for a ready channel.
        if (transportStarted) {
          this.suppressClose = true;
          await this.stopConnection();
          if (!this.isCurrentCycle(version, signal)) return;
        }

        failedAttempts += 1;
        const retryReason = toError(error);
        const elapsedMilliseconds = Math.max(
          0,
          this.scheduler.now() - startedAtMilliseconds,
        );
        const retryDelay = this.initialRetryPolicy.nextRetryDelayInMilliseconds({
          elapsedMilliseconds,
          previousRetryCount: failedAttempts - 1,
          retryReason,
        });

        if (retryDelay === null) {
          this.cycleAbortController = null;
          const failure = summarizeFailure(error);
          this.updateSnapshot({
            attempt: failedAttempts,
            failure,
            nextRetryAtMilliseconds: null,
            phase: 'failed',
          });
          this.reportExhaustion({
            attempts: failedAttempts,
            connectionName: this.connectionName,
            elapsedMilliseconds,
            failure,
            source: 'initial-start',
          });
          return;
        }

        this.updateSnapshot({
          attempt: failedAttempts + 1,
          failure: summarizeFailure(error),
          nextRetryAtMilliseconds: this.scheduler.now() + retryDelay,
          phase: 'connecting',
        });

        try {
          await this.scheduler.delay(retryDelay, signal);
        } catch {
          return;
        }
      }
    }
  }

  private handleReconnecting(error?: Error) {
    if (!this.canConnect() || this.suppressClose) return;

    this.cancelStartCycle();
    this.reconnectStartedAtMilliseconds = this.scheduler.now();
    this.updateSnapshot({
      attempt: null,
      failure: error ? summarizeFailure(error) : null,
      nextRetryAtMilliseconds: null,
      phase: 'reconnecting',
    });
  }

  private handleReconnected() {
    if (!this.canConnect() || this.suppressClose) return;

    const version = ++this.cycleVersion;
    void this.completeAutomaticReconnect(version);
  }

  private async completeAutomaticReconnect(version: number) {
    try {
      await this.onConnected?.('automatic-reconnect');
      if (version !== this.cycleVersion || !this.canConnect()) return;

      this.reconnectStartedAtMilliseconds = null;
      this.updateSnapshot({
        attempt: null,
        failure: null,
        nextRetryAtMilliseconds: null,
        phase: 'connected',
      });
    } catch {
      if (version !== this.cycleVersion || !this.canConnect()) return;

      // A transport reconnect is incomplete until consumer recovery succeeds.
      // Restarting creates a bounded, cancellable retry cycle for that work.
      void this.restartImmediately();
    }
  }

  private handleClosed(error?: Error) {
    if (this.suppressClose || !this.desired || this.disposed) return;

    const blockedPhase = getBlockedPhase(this.environmentSnapshot);
    if (blockedPhase) {
      this.updateSnapshot({ ...stoppedSnapshot, phase: blockedPhase });
      return;
    }

    const failure = summarizeFailure(error);
    const elapsedMilliseconds =
      this.reconnectStartedAtMilliseconds === null
        ? null
        : Math.max(
            0,
            this.scheduler.now() - this.reconnectStartedAtMilliseconds,
          );
    this.reconnectStartedAtMilliseconds = null;
    this.updateSnapshot({
      attempt: null,
      failure,
      nextRetryAtMilliseconds: null,
      phase: 'failed',
    });
    this.reportExhaustion({
      attempts: null,
      connectionName: this.connectionName,
      elapsedMilliseconds,
      failure,
      source: 'automatic-reconnect',
    });
  }

  private reportExhaustion(event: RealtimeExhaustionEvent) {
    this.logger.warn('realtime_connection_retries_exhausted', event);
    this.onExhausted?.(event);
  }

  private cancelStartCycle() {
    const version = ++this.cycleVersion;
    this.cycleAbortController?.abort();
    this.cycleAbortController = null;
    return version;
  }

  private isCurrentCycle(version: number, signal: AbortSignal) {
    return version === this.cycleVersion && !signal.aborted && this.canConnect();
  }

  private canConnect() {
    return this.desired && !this.disposed;
  }

  private stopConnection() {
    this.stopPromise ??= this.connection
      .stop()
      .catch(() => undefined)
      .finally(() => {
        this.stopPromise = null;
      });
    return this.stopPromise;
  }

  private updateSnapshot(snapshot: RealtimeConnectionSnapshot) {
    if (snapshotsEqual(this.snapshot, snapshot)) return;

    this.snapshot = snapshot;
    this.listeners.forEach((listener) => listener());
  }
}

function getBlockedPhase(
  environment: RealtimeEnvironmentSnapshot,
): 'background' | 'offline' | null {
  if (!environment.foreground) return 'background';
  if (!environment.online) return 'offline';
  return null;
}

function toError(error: unknown) {
  return error instanceof Error
    ? error
    : new Error('The realtime connection attempt failed.');
}

function summarizeFailure(error: unknown): RealtimeFailureSummary {
  if (error instanceof Error && error.name === 'AbortError') {
    return { kind: 'aborted', name: 'AbortError' };
  }
  if (error instanceof Error && error.name === 'TimeoutError') {
    return { kind: 'timeout', name: 'TimeoutError' };
  }
  return { kind: 'connection', name: 'RealtimeConnectionError' };
}

function snapshotsEqual(
  left: RealtimeConnectionSnapshot,
  right: RealtimeConnectionSnapshot,
) {
  return (
    left.attempt === right.attempt &&
    left.nextRetryAtMilliseconds === right.nextRetryAtMilliseconds &&
    left.phase === right.phase &&
    left.failure?.kind === right.failure?.kind &&
    left.failure?.name === right.failure?.name
  );
}
