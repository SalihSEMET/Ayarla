import { Redirect } from 'expo-router';

import { NotificationInboxScreen } from '@/features/notifications/notification-inbox-screen';
import { useOptionalSessionQueryScope } from '@/services/query/use-session-query-scope';

export default function NotificationsRoute() {
  const scope = useOptionalSessionQueryScope();
  return scope ? <NotificationInboxScreen key={scope.sessionEpoch} /> : <Redirect href="/sign-in" />;
}
