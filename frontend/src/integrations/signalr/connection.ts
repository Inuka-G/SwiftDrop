import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { BACKEND_ORIGIN } from '../../lib/constants'

export function createSignalRConnection(accessToken?: string) {
  const hubUrl = import.meta.env.VITE_REALTIME_HUB_URL || `${BACKEND_ORIGIN}/hubs/tracking`

  return new HubConnectionBuilder()
    .withUrl(hubUrl, {
      accessTokenFactory: () => accessToken ?? '',
      withCredentials: true,
    })
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build()
}
