import {
  HubConnectionBuilder,
  HttpTransportType,
  LogLevel,
} from '@microsoft/signalr';

import { getHubUrl } from '@/services/api/api-config';

import { getRealtimeAccessToken } from './realtime-auth';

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
    .withAutomaticReconnect([0, 2_000, 5_000, 10_000, 30_000])
    .configureLogging(LogLevel.Warning)
    .build();
}
