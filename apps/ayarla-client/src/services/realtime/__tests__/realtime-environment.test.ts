import type { NetInfoState } from '@react-native-community/netinfo';
import type { AppStateStatus } from 'react-native';

import {
  createRealtimeEnvironment,
  type RealtimeEnvironmentSources,
} from '../realtime-environment';

type SourceHarness = {
  appState: (status: AppStateStatus) => void;
  network: (state: Partial<NetInfoState>) => void;
  sources: RealtimeEnvironmentSources;
  unsubscribeAppState: jest.Mock;
  unsubscribeNetwork: jest.Mock;
};

function createSources(initialAppState: AppStateStatus | null = 'active'): SourceHarness {
  let appStateListener: ((status: AppStateStatus) => void) | null = null;
  let networkListener: ((state: NetInfoState) => void) | null = null;
  let currentAppState = initialAppState;
  const unsubscribeAppState = jest.fn(() => {
    appStateListener = null;
  });
  const unsubscribeNetwork = jest.fn(() => {
    networkListener = null;
  });

  return {
    appState: (status) => {
      currentAppState = status;
      appStateListener?.(status);
    },
    network: (state) => networkListener?.(state as NetInfoState),
    sources: {
      getInitialAppState: () => currentAppState,
      subscribeAppState: (listener) => {
        appStateListener = listener;
        return unsubscribeAppState;
      },
      subscribeNetwork: (listener) => {
        networkListener = listener;
        return unsubscribeNetwork;
      },
    },
    unsubscribeAppState,
    unsubscribeNetwork,
  };
}

describe('createRealtimeEnvironment', () => {
  it('publishes AppState and explicit network reachability changes', () => {
    const harness = createSources();
    const environment = createRealtimeEnvironment(harness.sources);
    const listener = jest.fn();
    const unsubscribe = environment.subscribe(listener);

    harness.network({ isConnected: true, isInternetReachable: null });
    expect(environment.getSnapshot()).toEqual({ foreground: true, online: true });
    expect(listener).not.toHaveBeenCalled();

    harness.network({ isConnected: true, isInternetReachable: false });
    expect(environment.getSnapshot()).toEqual({ foreground: true, online: false });

    harness.appState('background');
    expect(environment.getSnapshot()).toEqual({ foreground: false, online: false });

    harness.appState('active');
    harness.network({ isConnected: true, isInternetReachable: true });
    expect(environment.getSnapshot()).toEqual({ foreground: true, online: true });
    expect(listener).toHaveBeenCalledTimes(4);

    unsubscribe();
    expect(harness.unsubscribeAppState).toHaveBeenCalledTimes(1);
    expect(harness.unsubscribeNetwork).toHaveBeenCalledTimes(1);
  });

  it('shares source subscriptions and detaches after the last listener', () => {
    const harness = createSources('inactive');
    const environment = createRealtimeEnvironment(harness.sources);
    const first = environment.subscribe(jest.fn());
    const second = environment.subscribe(jest.fn());

    expect(environment.getSnapshot().foreground).toBe(false);
    first();
    expect(harness.unsubscribeAppState).not.toHaveBeenCalled();
    second();
    expect(harness.unsubscribeAppState).toHaveBeenCalledTimes(1);
    expect(harness.unsubscribeNetwork).toHaveBeenCalledTimes(1);
  });

  it('refreshes AppState after a detached interval before publishing again', () => {
    const harness = createSources('active');
    const environment = createRealtimeEnvironment(harness.sources);
    const unsubscribe = environment.subscribe(jest.fn());

    harness.appState('background');
    expect(environment.getSnapshot().foreground).toBe(false);
    unsubscribe();

    harness.appState('active');
    expect(environment.getSnapshot().foreground).toBe(false);

    const listener = jest.fn();
    const unsubscribeAgain = environment.subscribe(listener);

    expect(environment.getSnapshot().foreground).toBe(true);
    expect(listener).toHaveBeenCalledTimes(1);
    unsubscribeAgain();
  });
});
