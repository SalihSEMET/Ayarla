import type { HubConnection } from '@microsoft/signalr';
import { useEffect, useMemo, useState, useSyncExternalStore } from 'react';

import { CappedExponentialRetryPolicy } from './capped-exponential-retry-policy';
import { createHubConnection } from './connection-factory';
import {
  RealtimeConnectionController,
  type RealtimeConnectionSource,
  type RealtimeExhaustionEvent,
} from './realtime-connection-controller';
import { realtimeEnvironment } from './realtime-environment';

export type RealtimeConnectedEvent = Readonly<{
  connection: HubConnection;
  source: RealtimeConnectionSource;
}>;

export type UseRealtimeConnectionOptions = {
  configureConnection?: (connection: HubConnection) => (() => void) | void;
  connectionKey: string;
  connectionName: string;
  enabled: boolean;
  onConnected?: (event: RealtimeConnectedEvent) => Promise<void> | void;
  onExhausted?: (event: RealtimeExhaustionEvent) => void;
  path: string;
};

function createKeyedHubConnection(path: string, _connectionKey: string) {
  return createHubConnection(path);
}

class RealtimeConnectionCallbacks {
  private onConnected?: UseRealtimeConnectionOptions['onConnected'];
  private onExhausted?: UseRealtimeConnectionOptions['onExhausted'];

  constructor(
    onConnected: UseRealtimeConnectionOptions['onConnected'],
    onExhausted: UseRealtimeConnectionOptions['onExhausted'],
  ) {
    this.onConnected = onConnected;
    this.onExhausted = onExhausted;
  }

  update(
    onConnected: UseRealtimeConnectionOptions['onConnected'],
    onExhausted: UseRealtimeConnectionOptions['onExhausted'],
  ) {
    this.onConnected = onConnected;
    this.onExhausted = onExhausted;
  }

  connected(event: RealtimeConnectedEvent) {
    return this.onConnected?.(event);
  }

  exhausted(event: RealtimeExhaustionEvent) {
    this.onExhausted?.(event);
  }
}

/**
 * Owns one foreground-aware SignalR connection and exposes its state through
 * React's external-store contract. Event handlers are installed before the
 * controller can start the connection.
 */
export function useRealtimeConnection({
  configureConnection,
  connectionKey,
  connectionName,
  enabled,
  onConnected,
  onExhausted,
  path,
}: UseRealtimeConnectionOptions) {
  const connection = useMemo(
    () => createKeyedHubConnection(path, `${connectionKey}:${connectionName}`),
    [connectionKey, connectionName, path],
  );
  const [callbacks] = useState(
    () => new RealtimeConnectionCallbacks(onConnected, onExhausted),
  );
  const controller = useMemo(
    () =>
      new RealtimeConnectionController({
        connection,
        connectionName,
        environment: realtimeEnvironment,
        initialRetryPolicy: new CappedExponentialRetryPolicy(),
        onConnected: (source) => callbacks.connected({ connection, source }),
        onExhausted: (event) => callbacks.exhausted(event),
      }),
    [callbacks, connection, connectionName],
  );
  const snapshot = useSyncExternalStore(
    controller.subscribe,
    controller.getSnapshot,
    controller.getSnapshot,
  );
  // Keep callbacks fresh without rebuilding a controller on every consumer
  // render. SignalR lifecycle callbacks cannot be unregistered from a
  // HubConnection, so controller identity follows connection identity only.
  useEffect(() => {
    callbacks.update(onConnected, onExhausted);
  }, [callbacks, onConnected, onExhausted]);

  useEffect(() => configureConnection?.(connection), [configureConnection, connection]);

  useEffect(() => {
    if (enabled) controller.start();
    else void controller.stop();

    return () => {
      void controller.stop();
    };
  }, [controller, enabled]);

  return {
    connected: snapshot.phase === 'connected',
    connection,
    retryNow: controller.retryNow,
    snapshot,
  };
}
