import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, Navigate, useNavigate, useParams } from 'react-router-dom'
import { createSignalRConnection } from '../../../integrations/signalr/connection'
import { onDeliveryStatusUpdated } from '../../../integrations/signalr/eventHandlers'
import { getErrorMessage } from '../../../lib/axios'
import { SiteHeader } from '../../home/components/SiteHeader'
import { useAuth } from '../../identity/useAuth'
import { merchantApi } from '../../merchants/api/merchant.api'
import type {
  MerchantDto,
  MerchantOrderDto,
  MerchantOrderStatusHistoryEntryDto,
} from '../../merchants/types/merchant.types'
import { webhooksApi } from '../api/webhooks.api'
import type {
  WebhookDeliveriesPage,
  WebhookDeliveryDto,
  WebhookEndpointDto,
} from '../types/webhook.types'
import '../../merchants/pages/MerchantPortalPage.css'
import './MerchantOrderDeliveryLogPage.css'

const PARCEL_STEPS = ['Created', 'PickedUp', 'InTransit', 'OutForDelivery', 'Delivered']

function formatDateTime(value: string | null | undefined): string {
  if (!value) return '—'
  const parsed = new Date(value)
  if (Number.isNaN(parsed.getTime())) return '—'
  return new Intl.DateTimeFormat('en-LK', {
    dateStyle: 'medium',
    timeStyle: 'short',
  }).format(parsed)
}

function formatStatusLabel(status: string): string {
  return status.replace(/([a-z])([A-Z])/g, '$1 $2')
}

function getParcelStatusClass(status: string): string {
  const normalized = status.toLowerCase()
  if (normalized.includes('deliver') && !normalized.includes('out')) {
    return 'sd-wh-status sd-wh-status--delivered'
  }
  if (normalized.includes('fail') || normalized.includes('cancel')) {
    return 'sd-wh-status sd-wh-status--failed'
  }
  if (normalized.includes('transit') || normalized.includes('picked') || normalized.includes('out')) {
    return 'sd-wh-status sd-wh-status--transit'
  }
  return 'sd-wh-status sd-wh-status--pending'
}

function getWebhookStatusClass(status: string): string {
  const normalized = status.toLowerCase()
  if (normalized === 'delivered') return 'sd-wh-status sd-wh-status--delivered'
  if (normalized === 'failed') return 'sd-wh-status sd-wh-status--failed'
  if (normalized === 'retrying') return 'sd-wh-status sd-wh-status--retrying'
  return 'sd-wh-status sd-wh-status--pending'
}

function formatJsonPreview(raw: string): string {
  try {
    return JSON.stringify(JSON.parse(raw), null, 2)
  } catch {
    return raw
  }
}

export function MerchantOrderDeliveryLogPage() {
  const { user, isLoading: authLoading } = useAuth()
  const { orderId } = useParams<{ orderId?: string }>()
  const navigate = useNavigate()

  const [merchantProfile, setMerchantProfile] = useState<MerchantDto | null>(null)
  const [profileLoaded, setProfileLoaded] = useState(false)
  const [orders, setOrders] = useState<MerchantOrderDto[]>([])
  const [selectedOrder, setSelectedOrder] = useState<MerchantOrderDto | null>(null)
  const [orderHistory, setOrderHistory] = useState<MerchantOrderStatusHistoryEntryDto[]>([])
  const [orderLoading, setOrderLoading] = useState(false)
  const [orderError, setOrderError] = useState<string | null>(null)

  // Webhook endpoint state
  const [endpoint, setEndpoint] = useState<WebhookEndpointDto | null>(null)
  const [webhookUrlInput, setWebhookUrlInput] = useState('')
  const [webhookActiveInput, setWebhookActiveInput] = useState(true)
  const [showSecret, setShowSecret] = useState(false)
  const [copiedSecret, setCopiedSecret] = useState(false)
  const [savingEndpoint, setSavingEndpoint] = useState(false)
  const [rotatingSecret, setRotatingSecret] = useState(false)
  const [testingWebhook, setTestingWebhook] = useState(false)
  const [endpointFeedback, setEndpointFeedback] = useState<{
    type: 'success' | 'error'
    text: string
  } | null>(null)

  // Delivery log table state
  const [deliveriesPage, setDeliveriesPage] = useState<WebhookDeliveriesPage | null>(null)
  const [statusFilter, setStatusFilter] = useState<string>('')
  const [page, setPage] = useState(1)
  const [logsLoading, setLogsLoading] = useState(false)
  const [logsError, setLogsError] = useState<string | null>(null)
  const [retryingId, setRetryingId] = useState<string | null>(null)
  const [inspectedDelivery, setInspectedDelivery] = useState<WebhookDeliveryDto | null>(null)

  const pageSize = 15

  const loadSelectedOrderDetails = useCallback(async (targetOrderId: string) => {
    setOrderLoading(true)
    setOrderError(null)
    try {
      const [order, history] = await Promise.all([
        merchantApi.getMyOrder(targetOrderId),
        merchantApi.getMyOrderHistory(targetOrderId),
      ])
      setSelectedOrder(order)
      setOrderHistory(history)
    } catch (err) {
      setSelectedOrder(null)
      setOrderHistory([])
      setOrderError(getErrorMessage(err, 'Could not load order details.'))
    } finally {
      setOrderLoading(false)
    }
  }, [])

  const loadDeliveryLogs = useCallback(async () => {
    setLogsLoading(true)
    setLogsError(null)
    try {
      const result = orderId
        ? await webhooksApi.listOrderDeliveries(orderId, {
            status: statusFilter || undefined,
            page,
            pageSize,
          })
        : await webhooksApi.listDeliveries({
            status: statusFilter || undefined,
            page,
            pageSize,
          })
      setDeliveriesPage(result)
    } catch (err) {
      setLogsError(getErrorMessage(err, 'Could not load webhook delivery logs.'))
    } finally {
      setLogsLoading(false)
    }
  }, [orderId, page, statusFilter])

  const isApprovedMerchant = merchantProfile?.status.toLowerCase() === 'approved'

  useEffect(() => {
    if (authLoading || !user) return
    let cancelled = false
    void (async () => {
      try {
        const profile = await merchantApi.getMyMerchantProfile()
        if (cancelled) return
        setMerchantProfile(profile)
        setProfileLoaded(true)

        if (profile?.status.toLowerCase() === 'approved') {
          const [ordersPage, ep] = await Promise.all([
            merchantApi.getMyOrders({ page: 1, pageSize: 50 }),
            webhooksApi.getEndpoint(),
          ])
          if (cancelled) return
          setOrders(ordersPage.items)
          setEndpoint(ep)
          setWebhookUrlInput(ep.url ?? profile.webhookUrl ?? '')
          setWebhookActiveInput(ep.url ? ep.isActive : true)
        } else {
          setOrders([])
          setEndpoint(null)
        }
      } catch (err) {
        if (!cancelled) {
          setProfileLoaded(true)
          setOrderError(getErrorMessage(err, 'Unable to load merchant webhook workspace.'))
        }
      }
    })()
    return () => {
      cancelled = true
    }
  }, [authLoading, user])

  useEffect(() => {
    if (authLoading || !user || !isApprovedMerchant) return
    if (!orderId) {
      return
    }
    let cancelled = false
    void (async () => {
      try {
        const [order, history] = await Promise.all([
          merchantApi.getMyOrder(orderId),
          merchantApi.getMyOrderHistory(orderId),
        ])
        if (cancelled) return
        setSelectedOrder(order)
        setOrderHistory(history)
        setOrderError(null)
      } catch (err) {
        if (!cancelled) {
          setSelectedOrder(null)
          setOrderHistory([])
          setOrderError(getErrorMessage(err, 'Could not load order details.'))
        }
      } finally {
        if (!cancelled) {
          setOrderLoading(false)
        }
      }
    })()
    return () => {
      cancelled = true
    }
  }, [authLoading, user, isApprovedMerchant, orderId])

  useEffect(() => {
    if (authLoading || !user || !isApprovedMerchant) return
    let cancelled = false
    void (async () => {
      try {
        const result = orderId
          ? await webhooksApi.listOrderDeliveries(orderId, {
              status: statusFilter || undefined,
              page,
              pageSize,
            })
          : await webhooksApi.listDeliveries({
              status: statusFilter || undefined,
              page,
              pageSize,
            })
        if (!cancelled) {
          setDeliveriesPage(result)
          setLogsError(null)
        }
      } catch (err) {
        if (!cancelled) {
          setLogsError(getErrorMessage(err, 'Could not load webhook delivery logs.'))
        }
      } finally {
        if (!cancelled) {
          setLogsLoading(false)
        }
      }
    })()
    return () => {
      cancelled = true
    }
  }, [authLoading, user, isApprovedMerchant, orderId, page, statusFilter])

  // Real-time SignalR subscription for the currently viewed order's live status
  useEffect(() => {
    const activeTracking = orderId ? selectedOrder?.trackingNumber : undefined
    if (!activeTracking) {
      return
    }

    let connection: ReturnType<typeof createSignalRConnection>
    try {
      connection = createSignalRConnection()
    } catch {
      return
    }
    let disposed = false
    let subscribed = false

    const normalize = (value: string) => value.trim().toUpperCase()

    const unsubscribe = onDeliveryStatusUpdated(connection, (update) => {
      if (normalize(update.trackingNumber) !== normalize(activeTracking)) return

      setSelectedOrder((prev) =>
        prev
          ? {
              ...prev,
              status: update.status,
            }
          : prev,
      )

      if (orderId) {
        void loadSelectedOrderDetails(orderId)
        setTimeout(() => {
          if (!disposed) void loadDeliveryLogs()
        }, 800)
      }
    })

    const subscribe = async () => {
      if (disposed || connection.state !== 'Connected' || subscribed) return
      await connection.invoke('SubscribeToTracking', activeTracking)
      if (!disposed) {
        subscribed = true
      }
    }

    connection.onreconnected(() => {
      subscribed = false
      void subscribe().catch(() => undefined)
    })

    connection.onclose(() => {
      subscribed = false
    })

    void (async () => {
      try {
        await connection.start()
        await subscribe()
      } catch {
        // Real-time connection unavailable; manual refresh remains available
      }
    })()

    return () => {
      disposed = true
      unsubscribe()
      void (async () => {
        try {
          if (subscribed && connection.state === 'Connected') {
            await connection.invoke('UnsubscribeFromTracking', activeTracking)
          }
        } catch {
          // Ignore cleanup errors
        } finally {
          if (connection.state !== 'Disconnected') {
            await connection.stop()
          }
        }
      })()
    }
  }, [selectedOrder?.trackingNumber, orderId, loadSelectedOrderDetails, loadDeliveryLogs])

  async function handleSaveEndpoint(e: React.FormEvent) {
    e.preventDefault()
    setEndpointFeedback(null)

    const trimmedUrl = webhookUrlInput.trim()
    if (trimmedUrl && !/^https?:\/\/.+/i.test(trimmedUrl)) {
      setEndpointFeedback({
        type: 'error',
        text: 'Webhook URL must begin with https:// or http://.',
      })
      return
    }

    setSavingEndpoint(true)
    try {
      const updated = await webhooksApi.upsertEndpoint({
        url: trimmedUrl || null,
        isActive: webhookActiveInput && Boolean(trimmedUrl),
      })
      setEndpoint(updated)
      setWebhookUrlInput(updated.url ?? '')
      setWebhookActiveInput(updated.isActive)
      setEndpointFeedback({
        type: 'success',
        text: updated.url
          ? `Webhook endpoint saved (${updated.isActive ? 'Active' : 'Paused'}).`
          : 'Webhook endpoint cleared.',
      })
    } catch (err) {
      setEndpointFeedback({
        type: 'error',
        text: getErrorMessage(err, 'Failed to update webhook endpoint.'),
      })
    } finally {
      setSavingEndpoint(false)
    }
  }

  async function handleRotateSecret() {
    setEndpointFeedback(null)
    setRotatingSecret(true)
    try {
      const updated = await webhooksApi.rotateSecret()
      setEndpoint(updated)
      setShowSecret(true)
      setEndpointFeedback({
        type: 'success',
        text: 'Signing secret rotated. Update your webhook consumer with the new secret.',
      })
    } catch (err) {
      setEndpointFeedback({
        type: 'error',
        text: getErrorMessage(err, 'Failed to rotate signing secret.'),
      })
    } finally {
      setRotatingSecret(false)
    }
  }

  async function handleSendTestWebhook() {
    setEndpointFeedback(null)
    setTestingWebhook(true)
    try {
      const delivery = await webhooksApi.sendTestWebhook(orderId)
      setEndpointFeedback({
        type: delivery.status === 'Delivered' ? 'success' : 'error',
        text:
          delivery.status === 'Delivered'
            ? `Test webhook delivered successfully (HTTP ${delivery.httpStatusCode ?? 200}).`
            : `Test webhook attempt recorded (${delivery.status}): ${delivery.errorMessage ?? 'Non-2xx response'}.`,
      })
      setPage(1)
      await loadDeliveryLogs()
    } catch (err) {
      setEndpointFeedback({
        type: 'error',
        text: getErrorMessage(err, 'Could not send test webhook.'),
      })
    } finally {
      setTestingWebhook(false)
    }
  }

  async function handleRetryDelivery(deliveryId: string) {
    setRetryingId(deliveryId)
    setLogsError(null)
    try {
      const updated = await webhooksApi.retryDelivery(deliveryId)
      if (inspectedDelivery?.id === deliveryId) {
        setInspectedDelivery(updated)
      }
      await loadDeliveryLogs()
    } catch (err) {
      setLogsError(getErrorMessage(err, 'Failed to retry webhook delivery.'))
    } finally {
      setRetryingId(null)
    }
  }

  function handleCopySecret() {
    if (!endpoint?.signingSecret) return
    void navigator.clipboard.writeText(endpoint.signingSecret)
    setCopiedSecret(true)
    setTimeout(() => setCopiedSecret(false), 2000)
  }

  function handleOrderSelectionChange(nextOrderId: string) {
    setPage(1)
    if (!nextOrderId) {
      setSelectedOrder(null)
      setOrderHistory([])
      navigate('/merchant/webhooks')
    } else {
      setOrderLoading(true)
      navigate(`/merchant/orders/${encodeURIComponent(nextOrderId)}`)
    }
  }

  const activeOrder = orderId ? selectedOrder : null

  const currentStepIndex = useMemo(() => {
    if (!activeOrder) return -1
    const idx = PARCEL_STEPS.findIndex(
      (s) => s.toLowerCase() === activeOrder.status.toLowerCase(),
    )
    return idx
  }, [activeOrder])

  const summary = deliveriesPage?.summary ?? {
    totalCount: 0,
    deliveredCount: 0,
    retryingCount: 0,
    failedCount: 0,
    pendingCount: 0,
  }

  const totalPages = Math.max(1, Math.ceil((deliveriesPage?.totalCount ?? 0) / pageSize))

  if (!authLoading && !user) {
    return <Navigate to="/login" replace />
  }

  return (
    <div className="sd-wh-page">
      <SiteHeader />

      <main className="sd-wh-container">
        {/* Top Bar with Breadcrumb & Order Selector */}
        <section className="sd-wh-topbar">
          <div>
            <nav className="sd-wh-breadcrumb" aria-label="Breadcrumb">
              <Link to="/merchant/portal?tab=bookings">Merchant Hub</Link>
              <span>/</span>
              <span>{activeOrder ? `Order ${activeOrder.trackingNumber}` : 'Webhook Delivery Log'}</span>
            </nav>
            <h1 className="sd-wh-title">
              {activeOrder
                ? `Order ${activeOrder.trackingNumber} — Status & Delivery Log`
                : `${merchantProfile?.businessName ?? 'Merchant'} — Webhook Delivery Log`}
            </h1>
            <p className="sd-wh-subtitle">
              Inspect live order status transitions, manage signed webhook callbacks, and audit every delivery attempt.
            </p>
          </div>

          <div className="sd-wh-topbar-controls">
            <select
              aria-label="Select merchant order"
              className="sd-wh-order-select"
              value={orderId ?? ''}
              onChange={(e) => handleOrderSelectionChange(e.target.value)}
            >
              <option value="">All Merchant Orders (Full Webhook Log)</option>
              {orders.map((order) => (
                <option key={order.parcelId} value={order.parcelId}>
                  {order.trackingNumber} — {order.recipientName} ({formatStatusLabel(order.status)})
                </option>
              ))}
            </select>

            <Link
              to="/merchant/portal?tab=bookings"
              className="sd-portal-btn sd-portal-btn--secondary"
              style={{ textDecoration: 'none' }}
            >
              ← Merchant Hub
            </Link>
          </div>
        </section>

        {profileLoaded && !merchantProfile && (
          <div className="sd-wh-alert sd-wh-alert--info" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '1rem' }}>
            <span>
              No merchant business profile is linked to <strong>{user?.email}</strong> yet. Register your merchant business to view orders and webhook delivery logs.
            </span>
            <Link to="/merchant/register" className="sd-portal-btn sd-portal-btn--primary" style={{ textDecoration: 'none' }}>
              Register Merchant Business →
            </Link>
          </div>
        )}

        {profileLoaded && merchantProfile && !isApprovedMerchant && (
          <div className="sd-wh-alert sd-wh-alert--info" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '1rem' }}>
            <span>
              Your merchant profile status is <strong>{merchantProfile.status}</strong>. Webhook delivery logs and order endpoints are enabled once approved by an admin.
            </span>
            <Link to="/merchant/status" className="sd-portal-btn sd-portal-btn--secondary" style={{ textDecoration: 'none' }}>
              View Application Status →
            </Link>
          </div>
        )}

        {orderError && (
          <div role="alert" className="sd-wh-alert sd-wh-alert--error">
            {orderError}
          </div>
        )}

        {/* Top Two-Column Grid: Specific Order Current Status + Webhook Configuration */}
        <section className="sd-wh-grid">
          {/* Left: Current Status & Order Lifecycle for the Specific Order */}
          <article className="sd-wh-card">
            <div className="sd-wh-card__header">
              <div>
                <div className="sd-wh-eyebrow">
                  <span>{activeOrder ? 'Order Current Status' : 'Merchant Orders'}</span>
                </div>
                <h2>
                  {activeOrder
                    ? `Tracking ${activeOrder.trackingNumber}`
                    : `Orders & Current Status (${orders.length})`}
                </h2>
              </div>

              {activeOrder && (
                <span className={getParcelStatusClass(activeOrder.status)}>
                  {formatStatusLabel(activeOrder.status)}
                </span>
              )}
            </div>

            <div className="sd-wh-card__body">
              {orderLoading && orderId ? (
                <p style={{ margin: 0, color: '#64748b' }}>Loading order status and lifecycle history...</p>
              ) : activeOrder ? (
                <>
                  {/* 5-step visual progress tracker */}
                  {activeOrder.status.toLowerCase() === 'failed' ? (
                    <div className="sd-wh-alert sd-wh-alert--error" style={{ marginBottom: '1.25rem' }}>
                      Delivery marked as <strong>Failed</strong>. Review the status history and webhook notifications below.
                    </div>
                  ) : (
                    <div className="sd-wh-stepper" aria-label="Order progress">
                      {PARCEL_STEPS.map((step, index) => {
                        const isDone = currentStepIndex > index
                        const isCurrent = currentStepIndex === index
                        return (
                          <div
                            key={step}
                            className={`sd-wh-step ${
                              isCurrent ? 'sd-wh-step--current' : isDone ? 'sd-wh-step--done' : ''
                            }`}
                          >
                            <span className="sd-wh-step__num">
                              {isDone ? '✓ Done' : isCurrent ? '● Current' : `Step ${index + 1}`}
                            </span>
                            <span className="sd-wh-step__label">{formatStatusLabel(step)}</span>
                          </div>
                        )
                      })}
                    </div>
                  )}

                  {/* Specific order metadata */}
                  <div className="sd-wh-meta-grid">
                    <div>
                      <span className="sd-wh-meta-label">Recipient</span>
                      <span className="sd-wh-meta-value">{activeOrder.recipientName}</span>
                    </div>
                    <div>
                      <span className="sd-wh-meta-label">Recipient Phone</span>
                      <span className="sd-wh-meta-value">{activeOrder.recipientPhone}</span>
                    </div>
                    <div>
                      <span className="sd-wh-meta-label">Delivery Address</span>
                      <span className="sd-wh-meta-value">{activeOrder.dropoffAddress}</span>
                    </div>
                    <div>
                      <span className="sd-wh-meta-label">Estimated Fee</span>
                      <span className="sd-wh-meta-value">LKR {activeOrder.estimatedFee.toFixed(2)}</span>
                    </div>
                    <div>
                      <span className="sd-wh-meta-label">Order Created</span>
                      <span className="sd-wh-meta-value">{formatDateTime(activeOrder.createdAtUtc)}</span>
                    </div>
                    <div>
                      <span className="sd-wh-meta-label">Order Actions</span>
                      <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap', marginTop: '0.15rem' }}>
                        <button
                          type="button"
                          className="sd-portal-btn sd-portal-btn--secondary"
                          style={{ height: '30px', padding: '0 0.65rem', fontSize: '0.76rem' }}
                          onClick={() => void merchantApi.downloadOrderReceipt(activeOrder.parcelId)}
                        >
                          Receipt PDF
                        </button>
                        <Link
                          to={`/track/${encodeURIComponent(activeOrder.trackingNumber)}`}
                          className="sd-portal-btn sd-portal-btn--secondary"
                          style={{ height: '30px', padding: '0 0.65rem', fontSize: '0.76rem', textDecoration: 'none' }}
                        >
                          Public Tracker ↗
                        </Link>
                      </div>
                    </div>
                  </div>

                  {/* Order Status Transition Timeline */}
                  <div className="sd-wh-timeline">
                    <h3 className="sd-wh-timeline__title">Order Status Transition Log ({orderHistory.length})</h3>
                    {orderHistory.length === 0 ? (
                      <p style={{ margin: 0, fontSize: '0.85rem', color: '#64748b' }}>
                        No status transitions recorded yet.
                      </p>
                    ) : (
                      <div className="sd-wh-timeline__list">
                        {orderHistory.map((entry, idx) => (
                          <div key={`${entry.occurredAtUtc}-${idx}`} className="sd-wh-timeline__item">
                            <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', flexWrap: 'wrap' }}>
                              <span className={getParcelStatusClass(entry.toStatus)}>
                                {entry.fromStatus
                                  ? `${formatStatusLabel(entry.fromStatus)} → ${formatStatusLabel(entry.toStatus)}`
                                  : formatStatusLabel(entry.toStatus)}
                              </span>
                              <span style={{ fontSize: '0.78rem', color: '#64748b', fontWeight: 600 }}>
                                by {entry.changedByRole}
                              </span>
                              {entry.note && (
                                <span style={{ color: '#334155' }}>• {entry.note}</span>
                              )}
                            </div>
                            <span style={{ fontSize: '0.78rem', color: '#64748b' }}>
                              {formatDateTime(entry.occurredAtUtc)}
                            </span>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                </>
              ) : orders.length > 0 ? (
                <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem' }}>
                  <p style={{ margin: 0, fontSize: '0.86rem', color: '#434655' }}>
                    Select any merchant order below to view its live status progress, status history, and order-specific webhook delivery log:
                  </p>
                  <div className="sd-wh-timeline__list">
                    {orders.map((order) => (
                      <div key={order.parcelId} className="sd-wh-timeline__item">
                        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.2rem' }}>
                          <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', flexWrap: 'wrap' }}>
                            <span className="sd-wh-mono">{order.trackingNumber}</span>
                            <span className={getParcelStatusClass(order.status)}>
                              {formatStatusLabel(order.status)}
                            </span>
                          </div>
                          <span style={{ fontSize: '0.82rem', color: '#334155' }}>
                            <strong>{order.recipientName}</strong> • {order.dropoffAddress} • LKR {order.estimatedFee.toFixed(2)}
                          </span>
                        </div>
                        <Link
                          to={`/merchant/orders/${encodeURIComponent(order.parcelId)}`}
                          className="sd-portal-btn sd-portal-btn--primary"
                          style={{ height: '32px', padding: '0 0.85rem', fontSize: '0.78rem', textDecoration: 'none' }}
                        >
                          Status &amp; Webhook Log →
                        </Link>
                      </div>
                    ))}
                  </div>
                </div>
              ) : (
                <div className="sd-wh-alert sd-wh-alert--info">
                  <span>
                    No merchant orders found yet. Book an order in the{' '}
                    <Link to="/merchant/portal?tab=bookings">Merchant Hub</Link> or via{' '}
                    <code>POST /api/v1/merchant/orders</code>.
                  </span>
                </div>
              )}
            </div>
          </article>

          {/* Right: Webhook Endpoint & Signing Secret Configuration */}
          <article className="sd-wh-card">
            <div className="sd-wh-card__header">
              <div>
                <div className="sd-wh-eyebrow">Webhook Endpoint &amp; Security</div>
                <h3>Callback Configuration</h3>
                <p>SwiftDrop signs every callback using HMAC-SHA256 (<code>X-SwiftDrop-Signature</code>).</p>
              </div>
              <span className={`sd-badge ${endpoint?.isActive && endpoint?.url ? 'sd-badge--active' : 'sd-badge--revoked'}`}>
                {endpoint?.isActive && endpoint?.url ? 'Active' : 'Inactive'}
              </span>
            </div>

            <div className="sd-wh-card__body" style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
              {endpointFeedback && (
                <div
                  className={`sd-wh-alert ${
                    endpointFeedback.type === 'success' ? 'sd-wh-alert--success' : 'sd-wh-alert--error'
                  }`}
                >
                  {endpointFeedback.text}
                </div>
              )}

              <form onSubmit={handleSaveEndpoint} style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
                <div className="sd-form-field">
                  <label className="sd-form-label" htmlFor="whEndpointUrl">
                    Webhook Callback URL
                  </label>
                  <input
                    id="whEndpointUrl"
                    className="sd-form-input"
                    type="url"
                    value={webhookUrlInput}
                    onChange={(e) => setWebhookUrlInput(e.target.value)}
                    placeholder="https://yourstore.lk/webhooks/swiftdrop"
                  />
                </div>

                <label style={{ display: 'flex', alignItems: 'center', gap: '0.55rem', fontSize: '0.86rem', fontWeight: 600, cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={webhookActiveInput}
                    onChange={(e) => setWebhookActiveInput(e.target.checked)}
                  />
                  <span>Enable automatic webhook callbacks on parcel status changes</span>
                </label>

                <div style={{ display: 'flex', gap: '0.65rem', flexWrap: 'wrap' }}>
                  <button
                    type="submit"
                    className="sd-portal-btn sd-portal-btn--primary"
                    disabled={savingEndpoint}
                  >
                    {savingEndpoint ? 'Saving...' : 'Save Endpoint'}
                  </button>

                  <button
                    type="button"
                    className="sd-portal-btn sd-portal-btn--secondary"
                    onClick={() => void handleSendTestWebhook()}
                    disabled={testingWebhook || !endpoint?.url || !endpoint?.isActive}
                    title={
                      !endpoint?.url || !endpoint?.isActive
                        ? 'Save an active webhook URL first'
                        : 'Send a signed test webhook event now'
                    }
                  >
                    {testingWebhook
                      ? 'Sending Test...'
                      : activeOrder
                        ? 'Send Test Webhook for Order'
                        : 'Send Test Webhook'}
                  </button>
                </div>
              </form>

              {/* Signing Secret Box */}
              <div style={{ borderTop: '1px solid #e2e7ff', paddingTop: '1rem' }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.4rem' }}>
                  <span className="sd-wh-meta-label" style={{ margin: 0 }}>
                    HMAC Signing Secret
                  </span>
                  <div style={{ display: 'flex', gap: '0.5rem' }}>
                    {endpoint?.signingSecret && (
                      <button
                        type="button"
                        onClick={() => setShowSecret((prev) => !prev)}
                        style={{
                          background: 'none',
                          border: 'none',
                          color: 'var(--color-primary, #004ac6)',
                          fontSize: '0.78rem',
                          fontWeight: 600,
                          cursor: 'pointer',
                        }}
                      >
                        {showSecret ? 'Hide' : 'Reveal'}
                      </button>
                    )}
                    <button
                      type="button"
                      onClick={() => void handleRotateSecret()}
                      disabled={rotatingSecret}
                      style={{
                        background: 'none',
                        border: 'none',
                        color: '#b91c1c',
                        fontSize: '0.78rem',
                        fontWeight: 600,
                        cursor: 'pointer',
                      }}
                    >
                      {rotatingSecret ? 'Rotating...' : 'Rotate Secret'}
                    </button>
                  </div>
                </div>

                <div className="sd-copy-box">
                  <code>
                    {endpoint?.signingSecret
                      ? showSecret
                        ? endpoint.signingSecret
                        : endpoint.secretPreview
                      : 'Save your endpoint or click Rotate Secret to generate a signing secret'}
                  </code>
                  {endpoint?.signingSecret && (
                    <button
                      type="button"
                      className={`sd-copy-btn ${copiedSecret ? 'sd-copy-btn--done' : ''}`}
                      onClick={handleCopySecret}
                    >
                      {copiedSecret ? '✓ Copied' : 'Copy'}
                    </button>
                  )}
                </div>
                <p style={{ margin: '0.45rem 0 0', fontSize: '0.76rem', color: '#64748b' }}>
                  Verify callbacks with <code>HMAC-SHA256(secret, &quot;{'{X-SwiftDrop-Timestamp}'}.{'{rawBody}'}&quot;)</code>.
                </p>
              </div>
            </div>
          </article>
        </section>

        {/* Summary Metrics Strip */}
        <section className="sd-wh-summary-grid" aria-label="Webhook delivery summary">
          <div className="sd-wh-summary-card">
            <span className="sd-wh-summary-card__label">Total Webhook Events</span>
            <p className="sd-wh-summary-card__value">{summary.totalCount}</p>
          </div>
          <div className="sd-wh-summary-card">
            <span className="sd-wh-summary-card__label">Delivered (2xx)</span>
            <p className="sd-wh-summary-card__value" style={{ color: '#166534' }}>
              {summary.deliveredCount}
            </p>
          </div>
          <div className="sd-wh-summary-card">
            <span className="sd-wh-summary-card__label">Scheduled Retry</span>
            <p className="sd-wh-summary-card__value" style={{ color: '#92400e' }}>
              {summary.retryingCount + summary.pendingCount}
            </p>
          </div>
          <div className="sd-wh-summary-card">
            <span className="sd-wh-summary-card__label">Failed (Exhausted)</span>
            <p className="sd-wh-summary-card__value" style={{ color: '#991b1b' }}>
              {summary.failedCount}
            </p>
          </div>
        </section>

        {/* Delivery Log Table */}
        <section className="sd-wh-card" aria-label="Webhook delivery log">
          <div className="sd-wh-card__header">
            <div>
              <h3>
                {activeOrder
                  ? `Webhook Delivery Log for ${activeOrder.trackingNumber}`
                  : 'All Merchant Webhook Deliveries'}
              </h3>
              <p>
                Every status change and test ping dispatched to your webhook endpoint, with HTTP status, backoff retries, and payload inspection.
              </p>
            </div>

            <div style={{ display: 'flex', alignItems: 'center', gap: '0.65rem', flexWrap: 'wrap' }}>
              <select
                aria-label="Filter webhook deliveries by status"
                className="sd-form-input"
                style={{ width: 'auto', minWidth: '160px', height: '38px' }}
                value={statusFilter}
                onChange={(e) => {
                  setStatusFilter(e.target.value)
                  setPage(1)
                }}
              >
                <option value="">All Delivery States</option>
                <option value="Delivered">Delivered</option>
                <option value="Retrying">Retrying</option>
                <option value="Failed">Failed</option>
                <option value="Pending">Pending</option>
              </select>

              <button
                type="button"
                className="sd-portal-btn sd-portal-btn--secondary"
                style={{ height: '38px' }}
                onClick={() => void loadDeliveryLogs()}
                disabled={logsLoading}
              >
                {logsLoading ? 'Refreshing...' : 'Refresh Log'}
              </button>
            </div>
          </div>

          {logsError && (
            <div style={{ padding: '1rem 1.75rem 0' }}>
              <div className="sd-wh-alert sd-wh-alert--error">{logsError}</div>
            </div>
          )}

          <div className="sd-table-wrap">
            <table className="sd-table">
              <thead>
                <tr>
                  <th>Timestamp</th>
                  {!orderId && <th>Order / Tracking</th>}
                  <th>Event &amp; Status Transition</th>
                  <th>Endpoint URL</th>
                  <th>Delivery Status</th>
                  <th>HTTP Code</th>
                  <th>Attempts</th>
                  <th style={{ textAlign: 'right' }}>Actions</th>
                </tr>
              </thead>
              <tbody>
                {logsLoading && !deliveriesPage ? (
                  <tr>
                    <td colSpan={orderId ? 7 : 8} className="sd-empty-state">
                      <p>Loading webhook delivery log...</p>
                    </td>
                  </tr>
                ) : !deliveriesPage || deliveriesPage.items.length === 0 ? (
                  <tr>
                    <td colSpan={orderId ? 7 : 8} className="sd-empty-state">
                      <p>
                        No webhook deliveries recorded{activeOrder ? ` for ${activeOrder.trackingNumber}` : ''} yet.
                        Configure an active webhook URL and click <strong>Send Test Webhook</strong> or update an order&apos;s status to trigger a callback.
                      </p>
                    </td>
                  </tr>
                ) : (
                  deliveriesPage.items.map((delivery) => (
                    <tr key={delivery.id}>
                      <td>
                        <div style={{ fontWeight: 600, fontSize: '0.84rem' }}>
                          {formatDateTime(delivery.lastAttemptAtUtc ?? delivery.createdAtUtc)}
                        </div>
                        <div style={{ fontSize: '0.74rem', color: '#64748b' }}>
                          Created {formatDateTime(delivery.createdAtUtc)}
                        </div>
                      </td>

                      {!orderId && (
                        <td>
                          {delivery.parcelId ? (
                            <Link
                              to={`/merchant/orders/${encodeURIComponent(delivery.parcelId)}`}
                              className="sd-wh-mono"
                              style={{ textDecoration: 'none' }}
                            >
                              {delivery.trackingNumber ?? delivery.parcelId.slice(0, 8)}
                            </Link>
                          ) : (
                            <span className="sd-wh-mono">{delivery.trackingNumber ?? 'Test Ping'}</span>
                          )}
                        </td>
                      )}

                      <td>
                        <div style={{ fontWeight: 700, fontSize: '0.84rem' }}>{delivery.eventType}</div>
                        <div style={{ fontSize: '0.76rem', color: '#434655', marginTop: '0.15rem' }}>
                          {delivery.previousStatus && delivery.newStatus
                            ? `${formatStatusLabel(delivery.previousStatus)} → ${formatStatusLabel(delivery.newStatus)}`
                            : delivery.newStatus
                              ? `Status: ${formatStatusLabel(delivery.newStatus)}`
                              : 'Connectivity Ping'}
                        </div>
                      </td>

                      <td>
                        <div className="sd-wh-url-cell" title={delivery.targetUrl}>
                          {delivery.targetUrl}
                        </div>
                      </td>

                      <td>
                        <span className={getWebhookStatusClass(delivery.status)}>{delivery.status}</span>
                        {delivery.errorMessage && (
                          <div
                            style={{
                              fontSize: '0.74rem',
                              color: '#991b1b',
                              marginTop: '0.25rem',
                              maxWidth: '220px',
                              overflowWrap: 'anywhere',
                            }}
                          >
                            {delivery.errorMessage}
                          </div>
                        )}
                      </td>

                      <td>
                        {delivery.httpStatusCode ? (
                          <span className="sd-wh-mono">HTTP {delivery.httpStatusCode}</span>
                        ) : (
                          <span style={{ fontSize: '0.8rem', color: '#64748b' }}>No Response</span>
                        )}
                      </td>

                      <td>
                        <div style={{ fontWeight: 600 }}>
                          {delivery.attemptCount} / {delivery.maxAttempts}
                        </div>
                        {delivery.status === 'Retrying' && delivery.nextRetryAtUtc && (
                          <div style={{ fontSize: '0.74rem', color: '#92400e' }}>
                            Next: {formatDateTime(delivery.nextRetryAtUtc)}
                          </div>
                        )}
                      </td>

                      <td style={{ textAlign: 'right' }}>
                        <div style={{ display: 'inline-flex', gap: '0.45rem' }}>
                          <button
                            type="button"
                            className="sd-portal-btn sd-portal-btn--secondary"
                            style={{ height: '32px', padding: '0 0.7rem', fontSize: '0.78rem' }}
                            onClick={() => setInspectedDelivery(delivery)}
                          >
                            Inspect
                          </button>
                          <button
                            type="button"
                            className="sd-portal-btn sd-portal-btn--primary"
                            style={{ height: '32px', padding: '0 0.7rem', fontSize: '0.78rem' }}
                            disabled={retryingId === delivery.id}
                            onClick={() => void handleRetryDelivery(delivery.id)}
                          >
                            {retryingId === delivery.id ? 'Retrying...' : 'Retry'}
                          </button>
                        </div>
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>

          {deliveriesPage && deliveriesPage.totalCount > pageSize && (
            <div className="sd-wh-pagination">
              <span>
                Page {deliveriesPage.page} of {totalPages} ({deliveriesPage.totalCount} total records)
              </span>
              <div style={{ display: 'flex', gap: '0.5rem' }}>
                <button
                  type="button"
                  className="sd-portal-btn sd-portal-btn--secondary"
                  style={{ height: '34px', padding: '0 0.85rem', fontSize: '0.8rem' }}
                  disabled={page <= 1}
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                >
                  Previous
                </button>
                <button
                  type="button"
                  className="sd-portal-btn sd-portal-btn--secondary"
                  style={{ height: '34px', padding: '0 0.85rem', fontSize: '0.8rem' }}
                  disabled={page >= totalPages}
                  onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                >
                  Next
                </button>
              </div>
            </div>
          )}
        </section>
      </main>

      {/* Payload & Delivery Attempt Inspector Modal */}
      {inspectedDelivery && (
        <div className="sd-modal-backdrop" onClick={() => setInspectedDelivery(null)}>
          <div className="sd-modal" style={{ maxWidth: '680px' }} onClick={(e) => e.stopPropagation()}>
            <div className="sd-modal__header">
              <h3>Webhook Delivery Details</h3>
              <p>
                Delivery ID: <code>{inspectedDelivery.id}</code>
              </p>
            </div>

            <div className="sd-wh-meta-grid">
              <div>
                <span className="sd-wh-meta-label">Event Type</span>
                <span className="sd-wh-meta-value">{inspectedDelivery.eventType}</span>
              </div>
              <div>
                <span className="sd-wh-meta-label">Status</span>
                <span className={getWebhookStatusClass(inspectedDelivery.status)}>
                  {inspectedDelivery.status}
                </span>
              </div>
              <div>
                <span className="sd-wh-meta-label">HTTP Code</span>
                <span className="sd-wh-meta-value">
                  {inspectedDelivery.httpStatusCode ?? 'No response'}
                </span>
              </div>
              <div>
                <span className="sd-wh-meta-label">Attempts</span>
                <span className="sd-wh-meta-value">
                  {inspectedDelivery.attemptCount} / {inspectedDelivery.maxAttempts}
                </span>
              </div>
            </div>

            <div>
              <span className="sd-wh-meta-label">X-SwiftDrop-Signature</span>
              <pre className="sd-wh-pre" style={{ maxHeight: '72px' }}>
                {inspectedDelivery.signatureHeader}
              </pre>
            </div>

            <div>
              <span className="sd-wh-meta-label">Request JSON Payload</span>
              <pre className="sd-wh-pre">{formatJsonPreview(inspectedDelivery.payloadJson)}</pre>
            </div>

            {(inspectedDelivery.responseBody || inspectedDelivery.errorMessage) && (
              <div>
                <span className="sd-wh-meta-label">Target Response / Error</span>
                <pre className="sd-wh-pre">
                  {inspectedDelivery.responseBody || inspectedDelivery.errorMessage}
                </pre>
              </div>
            )}

            <div className="sd-modal__actions">
              <button
                type="button"
                className="sd-portal-btn sd-portal-btn--secondary"
                onClick={() => void handleRetryDelivery(inspectedDelivery.id)}
                disabled={retryingId === inspectedDelivery.id}
              >
                {retryingId === inspectedDelivery.id ? 'Retrying...' : 'Retry Now'}
              </button>
              <button
                type="button"
                className="sd-portal-btn sd-portal-btn--primary"
                onClick={() => setInspectedDelivery(null)}
              >
                Close
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
