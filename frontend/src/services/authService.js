import apiClient, { setAccessToken } from './apiClient';
import {
  getStoredRefreshToken,
  isNativeApp,
  setStoredRefreshToken
} from './serverConfig';

function persistTokens(data) {
  setAccessToken(data?.accessToken);
  if (data?.refreshToken) {
    setStoredRefreshToken(data.refreshToken);
  }
}

export const authService = {
  async login(email, password) {
    const { data } = await apiClient.post('/auth/login', { email, password });
    persistTokens(data);
    return data;
  },
  async register(fullName, email, password, role = 'Customer') {
    const { data } = await apiClient.post('/auth/register', { fullName, email, password, role });
    persistTokens(data);
    return data;
  },
  async refresh() {
    const refreshToken = getStoredRefreshToken();
    const body = isNativeApp() && refreshToken ? { refreshToken } : undefined;
    const { data } = await apiClient.post('/auth/refresh', body);
    persistTokens(data);
    return data;
  },
  async logout() {
    try {
      const refreshToken = getStoredRefreshToken();
      const body = isNativeApp() && refreshToken ? { refreshToken } : undefined;
      await apiClient.post('/auth/logout', body);
    } finally {
      setAccessToken(null);
      setStoredRefreshToken(null);
    }
  },
  async forgotPassword(email) {
    const { data } = await apiClient.post('/auth/forgot-password', { email });
    return data;
  },
  async resetPassword(token, newPassword) {
    const { data } = await apiClient.post('/auth/reset-password', { token, newPassword });
    return data;
  }
};
