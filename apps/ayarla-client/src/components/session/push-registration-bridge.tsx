import NetInfo from '@react-native-community/netinfo';
import { type Href, useRouter } from 'expo-router';
import { useEffect } from 'react';
import { AppState, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { addNotificationResponseListener, addPushTokenChangeListener, getInitialNotificationUrl } from '@/services/notifications/device-notifications';
import { getSafeNotificationUrl } from '@/services/notifications/notification-presentation';
import { cancelPushRegistration, syncCurrentPushDevice, usePushRegistrationState } from '@/services/notifications/push-registration';
import { useSessionStore } from '@/services/session/session-store';

export function PushRegistrationBridge() {
  const router = useRouter();
  const userId = useSessionStore((state) => state.session?.userId);
  const epoch = useSessionStore((state) => state.sessionEpoch);
  const error = usePushRegistrationState((state) => state.error);

  useEffect(() => {
    let disposed = false;
    let attempts = 0;
    let busy = false;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const foreground = () => AppState.currentState !== 'background';
    const retry = async () => {
      if (disposed || busy || !userId || !foreground()) return;
      busy = true;
      if (timer) clearTimeout(timer);
      const succeeded = await syncCurrentPushDevice();
      busy = false;
      if (!disposed && foreground() && !succeeded && usePushRegistrationState.getState().status === 'error' && attempts < 8) {
        timer = setTimeout(() => { void retry(); }, Math.min(120000, 5000 * 2 ** attempts++));
      }
    };
    const wake = () => { attempts = 0; void retry(); };
    if (userId) wake();
    const unsubscribeNetwork = NetInfo.addEventListener((state) => {
      if (state.isConnected && state.isInternetReachable !== false) wake();
    });
    const appState = AppState.addEventListener('change', (state) => {
      if (state === 'active') wake();
      else if (timer) clearTimeout(timer);
    });
    const unsubscribeToken = addPushTokenChangeListener(wake);
    return () => {
      disposed = true;
      if (timer) clearTimeout(timer);
      unsubscribeNetwork(); appState.remove(); unsubscribeToken();
      cancelPushRegistration();
    };
  }, [userId, epoch]);

  useEffect(() => {
    if (!userId) return;
    const navigate = (value: string) => {
      const url = getSafeNotificationUrl(value);
      if (url) router.push(url as Href);
    };
    const initial = getInitialNotificationUrl();
    if (initial) navigate(initial);
    return addNotificationResponseListener(navigate);
  }, [router, userId, epoch]);

  return userId && error ? (
    <View style={{ padding: 12, gap: 8 }}>
      <AppText accessibilityRole="alert" accessibilityLiveRegion="polite">{error}</AppText>
      <AppButton label="Bildirim kaydını yeniden dene" variant="ghost" onPress={() => { void syncCurrentPushDevice(); }} />
    </View>
  ) : null;
}
