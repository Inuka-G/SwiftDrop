import { apiClient } from '../../../lib/axios'
import type {
  UpsertWebhookEndpointRequest,
  WebhookDeliveriesPage,
  WebhookDeliveryDto,
  WebhookEndpointDto,
} from '../types/webhook.types'

export const webhooksApi = {
  async getEndpoint(): Promise<WebhookEndpointDto> {
    const response = await apiClient.get<WebhookEndpointDto>('/webhooks/endpoint')
    return response.data
  },

  async upsertEndpoint(request: UpsertWebhookEndpointRequest): Promise<WebhookEndpointDto> {
    const response = await apiClient.put<WebhookEndpointDto>('/webhooks/endpoint', request)
    return response.data
  },

  async rotateSecret(): Promise<WebhookEndpointDto> {
    const response = await apiClient.post<WebhookEndpointDto>('/webhooks/endpoint/rotate-secret')
    return response.data
  },

  async sendTestWebhook(parcelId?: string): Promise<WebhookDeliveryDto> {
    const response = await apiClient.post<WebhookDeliveryDto>('/webhooks/test', {
      parcelId: parcelId ?? null,
    })
    return response.data
  },

  async listDeliveries(params?: {
    parcelId?: string
    status?: string
    page?: number
    pageSize?: number
  }): Promise<WebhookDeliveriesPage> {
    const response = await apiClient.get<WebhookDeliveriesPage>('/webhooks/deliveries', { params })
    return response.data
  },

  async listOrderDeliveries(
    parcelId: string,
    params?: { status?: string; page?: number; pageSize?: number },
  ): Promise<WebhookDeliveriesPage> {
    const response = await apiClient.get<WebhookDeliveriesPage>(
      `/webhooks/orders/${encodeURIComponent(parcelId)}/deliveries`,
      { params },
    )
    return response.data
  },

  async retryDelivery(deliveryId: string): Promise<WebhookDeliveryDto> {
    const response = await apiClient.post<WebhookDeliveryDto>(
      `/webhooks/deliveries/${encodeURIComponent(deliveryId)}/retry`,
    )
    return response.data
  },
}
