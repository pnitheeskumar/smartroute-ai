const SERVER_URL_KEY = 'sr_server_url';
const REFRESH_TOKEN_KEY = 'sr_refresh_token';
const DEFAULT_MOBILE_ORIGIN = import.meta.env.VITE_MOBILE_API_ORIGIN || 'http://10.0.2.2:5000';

export function isNativeApp() {
  if (typeof window === 'undefined') return false;
  return Boolean(window.Capacitor?.isNativePlatform?.());
}

export function normalizeServerOrigin(rawUrl) {
  if (!rawUrl || typeof rawUrl !== 'string') return '';
  let trimmed = rawUrl.trim();
  if (!trimmed) return '';
  if (!/^https?:\/\//i.test(trimmed)) {
    trimmed = `http://${trimmed}`;
  }
  trimmed = trimmed.replace(/\/+$/, '');
  if (trimmed.toLowerCase().endsWith('/api')) {
    trimmed = trimmed.slice(0, -4);
  }
  return trimmed.replace(/\/+$/, '');
}

export function getSavedServerOrigin() {
  if (typeof localStorage === 'undefined') return '';
  return normalizeServerOrigin(localStorage.getItem(SERVER_URL_KEY) || '');
}

export function getServerOrigin() {
  const saved = getSavedServerOrigin();
  if (saved) return saved;
  if (isNativeApp()) return normalizeServerOrigin(DEFAULT_MOBILE_ORIGIN);
  return '';
}

export function setServerOrigin(rawUrl) {
  const normalized = normalizeServerOrigin(rawUrl);
  if (typeof localStorage !== 'undefined') {
    if (normalized) {
      localStorage.setItem(SERVER_URL_KEY, normalized);
    } else {
      localStorage.removeItem(SERVER_URL_KEY);
    }
  }
  return getServerOrigin();
}

export function resetServerOrigin() {
  if (typeof localStorage !== 'undefined') {
    localStorage.removeItem(SERVER_URL_KEY);
  }
  return getServerOrigin();
}

export function getDefaultMobileOrigin() {
  return DEFAULT_MOBILE_ORIGIN;
}

export function getApiBaseUrl() {
  const origin = getServerOrigin();
  if (origin) return `${origin}/api`;
  return import.meta.env.VITE_API_BASE_URL || '/api';
}

export function getSignalRHubUrl() {
  const origin = getServerOrigin();
  if (origin) return `${origin}/hubs/tracking`;
  return import.meta.env.VITE_SIGNALR_HUB_URL || '/hubs/tracking';
}

export function getStoredRefreshToken() {
  if (!isNativeApp() || typeof localStorage === 'undefined') return null;
  return localStorage.getItem(REFRESH_TOKEN_KEY) || null;
}

export function setStoredRefreshToken(token) {
  if (!isNativeApp() || typeof localStorage === 'undefined') return;
  if (token) {
    localStorage.setItem(REFRESH_TOKEN_KEY, token);
  } else {
    localStorage.removeItem(REFRESH_TOKEN_KEY);
  }
}
