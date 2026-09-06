import NetInfo, { type NetInfoState } from '@react-native-community/netinfo';
import { AppState, type AppStateStatus } from 'react-native';

export type RealtimeEnvironmentSnapshot = Readonly<{
  foreground: boolean;
  online: boolean;
}>;

export type RealtimeEnvironment = {
  getSnapshot: () => RealtimeEnvironmentSnapshot;
  subscribe: (listener: () => void) => () => void;
};

export type RealtimeEnvironmentSources = {
  getInitialAppState: () => AppStateStatus | null;
  subscribeAppState: (
    listener: (status: AppStateStatus) => void,
  ) => () => void;
  subscribeNetwork: (listener: (state: NetInfoState) => void) => () => void;
};

const nativeSources: RealtimeEnvironmentSources = {
  getInitialAppState: () => AppState.currentState,
  subscribeAppState: (listener) => {
    const subscription = AppState.addEventListener('change', listener);
    return () => subscription.remove();
  },
  subscribeNetwork: (listener) => NetInfo.addEventListener(listener),
};

/**
 * Shares one NetInfo/AppState subscription between all foreground SignalR
 * connections. An unknown initial reachability value is treated optimistically;
 * only an explicit `false` pauses connection work.
 */
export function createRealtimeEnvironment(
  sources: RealtimeEnvironmentSources = nativeSources,
): RealtimeEnvironment {
  const initialAppState = sources.getInitialAppState();
  let snapshot: RealtimeEnvironmentSnapshot = {
    foreground: initialAppState === null || initialAppState === 'active',
    online: true,
  };
  const listeners = new Set<() => void>();
  let unsubscribeAppState: (() => void) | null = null;
  let unsubscribeNetwork: (() => void) | null = null;

  const publish = (next: RealtimeEnvironmentSnapshot) => {
    if (
      next.foreground === snapshot.foreground &&
      next.online === snapshot.online
    ) {
      return;
    }

    snapshot = next;
    listeners.forEach((listener) => listener());
  };

  const attach = () => {
    if (unsubscribeAppState || unsubscribeNetwork) return;

    unsubscribeAppState = sources.subscribeAppState((status) => {
      publish({ ...snapshot, foreground: status === 'active' });
    });
    const currentAppState = sources.getInitialAppState();
    publish({
      ...snapshot,
      foreground: currentAppState === null || currentAppState === 'active',
    });
    unsubscribeNetwork = sources.subscribeNetwork((state) => {
      publish({
        ...snapshot,
        online:
          state.isConnected !== false && state.isInternetReachable !== false,
      });
    });
  };

  const detach = () => {
    unsubscribeAppState?.();
    unsubscribeNetwork?.();
    unsubscribeAppState = null;
    unsubscribeNetwork = null;
  };

  return {
    getSnapshot: () => snapshot,
    subscribe: (listener) => {
      listeners.add(listener);
      attach();
      return () => {
        listeners.delete(listener);
        if (listeners.size === 0) detach();
      };
    },
  };
}

export const realtimeEnvironment = createRealtimeEnvironment();
