export type WebhookDeliveryStatus = 'Pending' | 'Delivered' | 'Retrying' | 'Failed'

export interface WebhookEndpointDto {
  id: string
  merchantId: string
  url: string | null
  isActive: boolean
  hasSecret: boolean
  secretPreview: string | null
  signingSecret: string | null
  createdAtUtc: string
  updatedAtUtc: string
}

export interface UpsertWebhookEndpointRequest {
  url: string | null
  isActive: boolean
}

export interface WebhookDeliveryDto {
  id: string
  merchantId: string
  eventId: string
  parcelId: string | null
  trackingNumber: string | null
  eventType: string
  previousStatus: string | null
  newStatus: string | null
  targetUrl: string
  status: WebhookDeliveryStatus | string
  attemptCount: number
  maxAttempts: number
  httpStatusCode: number | null
  responseBody: string | null
  errorMessage: string | null
  payloadJson: string
  signatureHeader: string
  createdAtUtc: string
  lastAttemptAtUtc: string | null
  nextRetryAtUtc: string | null
  deliveredAtUtc: string | null
}

export interface WebhookDeliverySummaryDto {
  totalCount: number
  deliveredCount: number
  retryingCount: number
  failedCount: number
  pendingCount: number
}

export interface WebhookDeliveriesPage {
  items: WebhookDeliveryDto[]
  page: number
  pageSize: number
  totalCount: number
  summary: WebhookDeliverySummaryDto
}
