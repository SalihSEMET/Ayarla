import type { HubConnection } from '@microsoft/signalr';
import { act, renderHook } from '@testing-library/react-native';
import { StrictMode, type PropsWithChildren } from 'react';

import { createHubConnection } from '../connection-factory';
import { RealtimeConnectionController } from '../realtime-connection-controller';
import { useRealtimeConnection } from '../use-realtime-connection';

jest.mock('../connection-factory', () => ({
  createHubConnection: jest.fn(),
}));
jest.mock('../realtime-environment', () => ({
  realtimeEnvironment: {
    getSnapshot: jest.fn(() => ({ foreground: true, online: true })),
    subscribe: jest.fn(() => () => undefined),
  },
}));

class FakeConnection {
  private reconnected: (() => void) | null = null;
  private reconnecting: (() => void) | null = null;

  readonly start = jest.fn(() => Promise.resolve());
  readonly stop = jest.fn(() => Promise.resolve());

  onclose(_callback: (error?: Error) => void) {}

  onreconnected(callback: () => void) {
    this.reconnected = callback;
  }

  onreconnecting(callback: () => void) {
    this.reconnecting = callback;
  }

  emitReconnected() {
    this.reconnected?.();
  }

  emitReconnecting() {
    this.reconnecting?.();
  }
}

async function flushPromises() {
  for (let index = 0; index < 10; index += 1) await Promise.resolve();
}

describe('useRealtimeConnection', () => {
  beforeEach(() => {
    jest.clearAllMocks();
  });

  it('keeps one controller and invokes the latest recovery callback', async () => {
    const connection = new FakeConnection();
    jest
      .mocked(createHubConnection)
      .mockReturnValue(connection as unknown as HubConnection);
    const firstCallback = jest.fn(() => Promise.resolve());
    const secondCallback = jest.fn(() => Promise.resolve());
    const { result, rerender, unmount } = await renderHook(
      (onConnected: typeof firstCallback) =>
        useRealtimeConnection({
          connectionKey: 'session-1',
          connectionName: 'test-channel',
          enabled: true,
          onConnected,
          path: '/hubs/test',
        }),
      { initialProps: firstCallback },
    );
    await act(flushPromises);

    expect(createHubConnection).toHaveBeenCalledTimes(1);
    expect(connection.start).toHaveBeenCalledTimes(1);
    expect(firstCallback).toHaveBeenCalledWith(
      expect.objectContaining({ source: 'initial-start' }),
    );

    await rerender(secondCallback);
    await act(() => {
      connection.emitReconnecting();
      connection.emitReconnected();
    });
    await act(flushPromises);

    expect(createHubConnection).toHaveBeenCalledTimes(1);
    expect(connection.start).toHaveBeenCalledTimes(1);
    expect(firstCallback).toHaveBeenCalledTimes(1);
    expect(secondCallback).toHaveBeenCalledWith(
      expect.objectContaining({ source: 'automatic-reconnect' }),
    );
    expect(result.current?.snapshot.phase).toBe('connected');

    await unmount();
  });

  it('keeps StrictMode effect cleanup reversible', async () => {
    const connection = new FakeConnection();
    const dispose = jest.spyOn(
      RealtimeConnectionController.prototype,
      'dispose',
    );
    jest
      .mocked(createHubConnection)
      .mockReturnValue(connection as unknown as HubConnection);
    const wrapper = ({ children }: PropsWithChildren) => (
      <StrictMode>{children}</StrictMode>
    );
    const { result, unmount } = await renderHook(
      () =>
        useRealtimeConnection({
          connectionKey: 'strict-session',
          connectionName: 'strict-channel',
          enabled: true,
          path: '/hubs/strict',
        }),
      { wrapper },
    );

    await act(flushPromises);

    expect(result.current?.snapshot.phase).toBe('connected');
    expect(connection.start).toHaveBeenCalledTimes(1);

    await unmount();
    expect(connection.stop).toHaveBeenCalledTimes(1);
    expect(dispose).not.toHaveBeenCalled();
    dispose.mockRestore();
  });
});
