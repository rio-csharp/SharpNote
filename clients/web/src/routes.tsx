import { Component, Fragment, lazy, Suspense, type ErrorInfo, type ReactNode } from 'react';
import { Navigate, Route, Routes, useLocation } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import { translate } from '@core/i18n/translator';
import { stripAccessCodeFromHash } from '@core/notebooks/access-code-storage';
import { authLink, safeDestination } from '@core/routing/return-url';
import { App } from './App';

const Home = lazy(() => import('@features/home/Home').then((module) => ({ default: module.Home })));
const NotebookWorkspace = lazy(() =>
  import('@features/notebook/NotebookWorkspace').then((module) => ({
    default: module.NotebookWorkspace,
  })),
);
const Login = lazy(() =>
  import('@features/login/Login').then((module) => ({ default: module.Login })),
);
const Register = lazy(() =>
  import('@features/register/Register').then((module) => ({ default: module.Register })),
);
const IntegrationsPage = lazy(() =>
  import('@features/settings/IntegrationsPage').then((module) => ({
    default: module.IntegrationsPage,
  })),
);
const PersonalAccessTokens = lazy(() =>
  import('@features/tokens/PersonalAccessTokens').then((module) => ({
    default: module.PersonalAccessTokens,
  })),
);
const ConnectedApps = lazy(() =>
  import('@features/oauth/ConnectedApps').then((module) => ({
    default: module.ConnectedApps,
  })),
);
const ProfilePage = lazy(() =>
  import('@features/profile/ProfilePage').then((module) => ({ default: module.ProfilePage })),
);
const OAuthAuthorizePage = lazy(() =>
  import('@features/oauth/OAuthAuthorizePage').then((module) => ({
    default: module.OAuthAuthorizePage,
  })),
);

interface ErrorBoundaryState {
  hasError: boolean;
}

class RouteErrorBoundary extends Component<{ children: ReactNode }, ErrorBoundaryState> {
  override state: ErrorBoundaryState = { hasError: false };

  static getDerivedStateFromError(): ErrorBoundaryState {
    return { hasError: true };
  }

  override componentDidCatch(error: Error, info: ErrorInfo): void {
    console.error('RouteErrorBoundary caught error:', error, info);
  }

  override render(): ReactNode {
    if (!this.state.hasError) {
      return this.props.children;
    }

    return (
      <div className="flex min-h-dvh flex-col items-center justify-center gap-4 px-4 text-center">
        <p className="text-base font-medium text-ink" role="alert">
          {translate('errorBoundary.title')}
        </p>
        <button className="btn btn--tonal" type="button" onClick={() => window.location.reload()}>
          {translate('errorBoundary.reload')}
        </button>
      </div>
    );
  }
}

export function GuestRoute({ children }: { children: ReactNode }) {
  const { status, isAuthenticated } = useAuth();
  const { search } = useLocation();
  const destination = safeDestination(new URLSearchParams(search).get('returnUrl'));
  if (status === 'initializing' || status === 'unavailable') return null;
  return isAuthenticated ? <Navigate to={destination} replace /> : <>{children}</>;
}

export function AuthRoute({ children }: { children: ReactNode }) {
  const { status, sessionId, user } = useAuth();
  const location = useLocation();
  const returnUrl = location.pathname + location.search + stripAccessCodeFromHash(location.hash);

  if (status === 'initializing' || status === 'unavailable') return null;
  return status === 'authenticated' ? (
    <Fragment key={sessionId ?? user?.id}>{children}</Fragment>
  ) : (
    <Navigate to={authLink('/login', returnUrl)} replace />
  );
}

function RouteLoadingFallback() {
  return (
    <div className="flex min-h-dvh items-center justify-center px-4">
      <p className="text-sm text-muted" role="status">
        {translate('notebooks.loading')}
      </p>
    </div>
  );
}

export function AppRoutes() {
  return (
    <RouteErrorBoundary>
      <Suspense fallback={<RouteLoadingFallback />}>
        <Routes>
          <Route element={<App />}>
            <Route index element={<Home />} />
            <Route path="/n/:userName/:notebookSlug" element={<NotebookWorkspace />} />
            <Route path="/n/:userName/:notebookSlug/:pageSlug" element={<NotebookWorkspace />} />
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
            <Route
              path="/settings/profile"
              element={
                <AuthRoute>
                  <ProfilePage />
                </AuthRoute>
              }
            />
            <Route
              path="/settings/tokens"
              element={
                <AuthRoute>
                  <IntegrationsPage>
                    <PersonalAccessTokens />
                    <ConnectedApps />
                  </IntegrationsPage>
                </AuthRoute>
              }
            />
            <Route
              path="/connect/authorize"
              element={
                <AuthRoute>
                  <OAuthAuthorizePage />
                </AuthRoute>
              }
            />
            <Route path="*" element={<Navigate to="/" replace />} />
          </Route>
        </Routes>
      </Suspense>
    </RouteErrorBoundary>
  );
}
