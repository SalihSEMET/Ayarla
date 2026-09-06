import {
  HubConnectionBuilder,
  HttpTransportType,
  LogLevel,
} from '@microsoft/signalr';

import { getHubUrl } from '@/services/api/api-config';

import { CappedExponentialRetryPolicy } from './capped-exponential-retry-policy';
import { getRealtimeAccessToken } from './realtime-auth';

const automaticReconnectPolicy = new CappedExponentialRetryPolicy({
  baseDelayMilliseconds: 1_000,
  maxDelayMilliseconds: 30_000,
  maxElapsedMilliseconds: 2 * 60_000,
  maxRetryAttempts: 6,
});

export function createHubConnection(path: string) {
  return new HubConnectionBuilder()
    .withUrl(getHubUrl(path), {
      accessTokenFactory: getRealtimeAccessToken,
      transport:
        HttpTransportType.WebSockets |
        HttpTransportType.ServerSentEvents |
        HttpTransportType.LongPolling,
      withCredentials: true,
    })
    .withAutomaticReconnect(automaticReconnectPolicy)
    .configureLogging(LogLevel.Warning)
    .build();
}
