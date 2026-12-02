import { createBrowserRouter } from 'react-router-dom'
import { AIAssistantPage } from '../features/ai-assistant'
import {
  CourierLayout,
  DeliveryDetailPage,
  ProofOfDeliveryPage,
  RunsPage,
  ShiftPage,
} from '../features/courier'
import { HomePage } from '../features/home'
import {
  GoogleCallbackPage,
  LoginPage,
  SignupPage,
  UserManagementPage,
} from '../features/identity'
import {
  AdminMerchantQueuePage,
  MerchantPortalPage,
  MerchantRegistrationPage,
  MerchantStatusPage,
} from '../features/merchants'
import { MerchantOrderDeliveryLogPage } from '../features/webhooks'
import {
  CreateBookingPage,
  CustomerDashboardPage,
  CustomerHistoryPage,
  PublicTrackingPage,
} from '../features/parcels'
import { ROLES } from '../lib/constants'
import { AppLayout } from './layout/AppLayout'
import { AdminLayout } from './layout/AdminLayout'
import { ReportsPage } from '../features/reporting'
import { ZonesPricingPage } from '../features/pricing'
import { RequireRole } from './RequireRole'
import {
  AdminDashboardPage,
  CourierWorkloadPage,
  DispatchBoardPage,
} from '../features/dispatch'
import '../styles/index.css'
import '../styles/swiftdrop.css'

export const router = createBrowserRouter([
  // Public pages with their own full-page design
  { index: true, element: <HomePage /> },
  { path: 'login', element: <LoginPage /> },
  { path: 'signup', element: <SignupPage /> },
  { path: 'merchant/register', element: <MerchantRegistrationPage /> },
  { path: 'merchant/status', element: <MerchantStatusPage /> },
  { path: 'merchant/portal', element: <MerchantPortalPage /> },
  { path: 'merchant/orders/:orderId', element: <MerchantOrderDeliveryLogPage /> },
  { path: 'merchant/webhooks', element: <MerchantOrderDeliveryLogPage /> },
  { path: 'auth/google/callback', element: <GoogleCallbackPage /> },

  // Signed-in workspaces
  {
    element: <AppLayout />,
    children: [
      { path: "customer", element: <RequireRole roles={[ROLES.customer]}><CustomerDashboardPage /></RequireRole> },
      { path: "book", element: <RequireRole roles={[ROLES.customer]}><CreateBookingPage /></RequireRole> },
      { path: "history", element: <RequireRole roles={[ROLES.customer]}><CustomerHistoryPage /></RequireRole> },
      { path: "track", element: <PublicTrackingPage /> }, // Public Tracking (No login required)
      { path: "track/:trackingNumber", element: <PublicTrackingPage /> }, // Public Tracking (No login required)
      { path: "assistant", element: <AIAssistantPage /> },
    ],
  },

  // Courier app: its own phone-style frame with a bottom tab bar
  {
    path: 'courier',
    element: (
      <RequireRole roles={[ROLES.courier]}>
        <CourierLayout />
      </RequireRole>
    ),
    children: [
      { index: true, element: <RunsPage view="active" /> },
      { path: 'completed', element: <RunsPage view="completed" /> },
      { path: 'shift', element: <ShiftPage /> },
      { path: 'deliveries/:id', element: <DeliveryDetailPage /> },
      { path: 'deliveries/:id/proof', element: <ProofOfDeliveryPage /> },
    ],
  },

  // Admin routes
  {
    path: 'admin',
    element: <RequireRole roles={[ROLES.admin, ROLES.dispatcher]}><AdminLayout /></RequireRole>,
    children: [
      { index: true, element: <AdminDashboardPage /> },
      { path: 'merchants', element: <AdminMerchantQueuePage /> },
      { path: 'dispatch', element: <DispatchBoardPage /> },
      { path: 'couriers', element: <CourierWorkloadPage /> },
      { path: 'reports', element: <ReportsPage /> },
      { path: 'users', element: <UserManagementPage /> },
      { path: 'pricing', element: <RequireRole roles={[ROLES.admin]}><ZonesPricingPage /></RequireRole> },
    ],
  },
])
