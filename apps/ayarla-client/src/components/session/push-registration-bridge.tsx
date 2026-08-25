import { type Href, useRouter } from 'expo-router';
import { useEffect } from 'react';

import {
  addNotificationResponseListener,
  getInitialNotificationUrl,
} from '@/services/notifications/device-notifications';
import { syncCurrentPushDevice } from '@/services/notifications/push-registration';
import { useSessionStore } from '@/services/session/session-store';

export function PushRegistrationBridge() {
  const router = useRouter();
  const userId = useSessionStore((state) => state.session?.userId);

  useEffect(() => {
    if (userId) void syncCurrentPushDevice();
  }, [userId]);

  useEffect(() => {
    const navigate = (url: string) => {
      if (url.startsWith('/')) router.push(url as Href);
    };
    const initialUrl = getInitialNotificationUrl();
    if (initialUrl) navigate(initialUrl);
    return addNotificationResponseListener(navigate);
  }, [router]);

  return null;
}
