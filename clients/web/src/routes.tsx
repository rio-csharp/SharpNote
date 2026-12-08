import { lazy, Suspense, type ReactNode } from 'react';
import { Navigate, Route, Routes, useLocation } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import { App } from './App';

const Home = lazy(() => import('@features/home/Home').then((module) => ({ default: module.Home })));
const Login = lazy(() =>
  import('@features/login/Login').then((module) => ({ default: module.Login })),
);
const Register = lazy(() =>
  import('@features/register/Register').then((module) => ({ default: module.Register })),
);

export function GuestRoute({ children }: { children: ReactNode }) {
  const { isAuthenticated } = useAuth();
  return isAuthenticated ? <Navigate to="/" replace /> : <>{children}</>;
}

export function AuthRoute({ children }: { children: ReactNode }) {
  const { isAuthenticated } = useAuth();
  const location = useLocation();
  const returnUrl = location.pathname + location.search;

  return isAuthenticated ? (
    <>{children}</>
  ) : (
    <Navigate to={`/login?returnUrl=${encodeURIComponent(returnUrl)}`} replace />
  );
}

export function AppRoutes() {
  return (
    <Suspense fallback={null}>
      <Routes>
        <Route element={<App />}>
          <Route index element={<Home />} />
          <Route
            path="/login"
            element={
              <GuestRoute>
                <Login />
              </GuestRoute>
            }
          />
          <Route
            path="/register"
            element={
              <GuestRoute>
                <Register />
              </GuestRoute>
            }
          />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Route>
      </Routes>
    </Suspense>
  );
}
