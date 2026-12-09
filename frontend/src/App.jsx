import { Suspense, lazy } from 'react';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { AuthProvider, useAuth } from './context/AuthContext';
import { SignalRProvider } from './context/SignalRContext';

const Login = lazy(() => import('./pages/auth/Login'));
const Register = lazy(() => import('./pages/auth/Register'));
const ForgotPassword = lazy(() => import('./pages/auth/ForgotPassword'));

const AdminDashboard = lazy(() => import('./pages/admin/AdminDashboard'));
const Shipments = lazy(() => import('./pages/admin/Shipments'));
const Operators = lazy(() => import('./pages/admin/Operators'));
const Analytics = lazy(() => import('./pages/admin/Analytics'));

const DriverDashboard = lazy(() => import('./pages/driver/DriverDashboard'));
const CustomerDashboard = lazy(() => import('./pages/customer/CustomerDashboard'));
const PublicTrack = lazy(() => import('./pages/customer/PublicTrack'));

function RouteLoader() {
  return (
    <div className="h-screen flex items-center justify-center bg-[#0A0A0B] text-xs text-[#A1A1AA]">
      Loading SmartRoute AI module...
    </div>
  );
}

function RoleHomeRedirect() {
  const { user, loading } = useAuth();
  if (loading) {
    return (
      <div className="h-screen flex items-center justify-center bg-[#0A0A0B] text-xs text-[#A1A1AA]">
        Loading SmartRoute AI...
      </div>
    );
  }
  if (!user) return <Navigate to="/login" replace />;
  if (user.role === 'Admin') return <Navigate to="/admin" replace />;
  if (user.role === 'Driver') return <Navigate to="/driver" replace />;
  return <Navigate to="/customer" replace />;
}

function RequireRole({ allowedRoles, children }) {
  const { user, loading } = useAuth();
  if (loading) {
    return (
      <div className="h-screen flex items-center justify-center bg-[#0A0A0B] text-xs text-[#A1A1AA]">
        Verifying session...
      </div>
    );
  }
  if (!user) return <Navigate to="/login" replace />;
  if (allowedRoles && !allowedRoles.includes(user.role)) {
    return <RoleHomeRedirect />;
  }
  return children;
}

export default function App() {
  return (
    <AuthProvider>
      <SignalRProvider>
        <BrowserRouter>
          <Suspense fallback={<RouteLoader />}>
            <Routes>
              <Route path="/" element={<RoleHomeRedirect />} />
              <Route path="/login" element={<Login />} />
              <Route path="/register" element={<Register />} />
              <Route path="/forgot-password" element={<ForgotPassword />} />
              <Route path="/track" element={<PublicTrack />} />
              <Route path="/track/:trackingId" element={<PublicTrack />} />

            <Route
              path="/admin"
              element={
                <RequireRole allowedRoles={['Admin']}>
                  <AdminDashboard />
                </RequireRole>
              }
            />
            <Route
              path="/admin/shipments"
              element={
                <RequireRole allowedRoles={['Admin']}>
                  <Shipments />
                </RequireRole>
              }
            />
            <Route
              path="/admin/operators"
              element={
                <RequireRole allowedRoles={['Admin']}>
                  <Operators />
                </RequireRole>
              }
            />
            <Route
              path="/admin/analytics"
              element={
                <RequireRole allowedRoles={['Admin']}>
                  <Analytics />
                </RequireRole>
              }
            />

            <Route
              path="/driver"
              element={
                <RequireRole allowedRoles={['Driver']}>
                  <DriverDashboard />
                </RequireRole>
              }
            />

            <Route
              path="/customer"
              element={
                <RequireRole allowedRoles={['Customer']}>
                  <CustomerDashboard />
                </RequireRole>
              }
            />

            <Route path="*" element={<RoleHomeRedirect />} />
            </Routes>
          </Suspense>
        </BrowserRouter>
      </SignalRProvider>
    </AuthProvider>
  );
}
