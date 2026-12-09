import axios from 'axios';
import {
  getApiBaseUrl,
  getStoredRefreshToken,
  isNativeApp,
  setStoredRefreshToken
} from './serverConfig';

let accessToken = null;
let refreshPromise = null;

export function setAccessToken(token) {
  accessToken = token || null;
}

export function getAccessToken() {
  return accessToken;
}

const apiClient = axios.create({
  withCredentials: true,
  headers: {
    'Content-Type': 'application/json'
  }
});

apiClient.interceptors.request.use((config) => {
  config.baseURL = getApiBaseUrl();
  if (accessToken) {
    config.headers.Authorization = `Bearer ${accessToken}`;
  }
  return config;
});

apiClient.interceptors.response.use(
  (response) => response,
  async (error) => {
    const original = error.config;
    if (
      error.response?.status === 401 &&
      original &&
      !original._retry &&
      !original.url?.includes('/auth/login') &&
      !original.url?.includes('/auth/refresh') &&
      !original.url?.includes('/auth/register')
    ) {
      original._retry = true;
      try {
        if (!refreshPromise) {
          const refreshToken = getStoredRefreshToken();
          const body = isNativeApp() && refreshToken ? { refreshToken } : undefined;
          refreshPromise = apiClient
            .post('/auth/refresh', body)
            .then((res) => {
              setAccessToken(res.data.accessToken);
              if (res.data.refreshToken) {
                setStoredRefreshToken(res.data.refreshToken);
              }
              return res.data.accessToken;
            })
            .finally(() => {
              refreshPromise = null;
            });
        }
        const newToken = await refreshPromise;
        if (newToken) {
          original.headers.Authorization = `Bearer ${newToken}`;
          return apiClient(original);
        }
      } catch {
        setAccessToken(null);
        setStoredRefreshToken(null);
      }
    }
    return Promise.reject(error);
  }
);

export default apiClient;
