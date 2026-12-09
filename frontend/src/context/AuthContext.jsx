import { createContext, useContext, useEffect, useState, useCallback } from 'react';
import { authService } from '../services/authService';
import { setAccessToken } from '../services/apiClient';

const AuthContext = createContext(null);
const SESSION_HINT_KEY = 'sr_session_hint';

export function AuthProvider({ children }) {
  const [user, setUser] = useState(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    let active = true;
    (async () => {
      if (!localStorage.getItem(SESSION_HINT_KEY)) {
        if (active) setLoading(false);
        return;
      }
      try {
        const res = await authService.refresh();
        if (active && res?.user) {
          setUser(res.user);
        }
      } catch {
        localStorage.removeItem(SESSION_HINT_KEY);
        setAccessToken(null);
        if (active) setUser(null);
      } finally {
        if (active) setLoading(false);
      }
    })();
    return () => {
      active = false;
    };
  }, []);

  const login = useCallback(async (email, password) => {
    const res = await authService.login(email, password);
    localStorage.setItem(SESSION_HINT_KEY, '1');
    setUser(res.user);
    return res.user;
  }, []);

  const register = useCallback(async (fullName, email, password, role = 'Customer') => {
    const res = await authService.register(fullName, email, password, role);
    localStorage.setItem(SESSION_HINT_KEY, '1');
    setUser(res.user);
    return res.user;
  }, []);

  const logout = useCallback(async () => {
    localStorage.removeItem(SESSION_HINT_KEY);
    await authService.logout();
    setUser(null);
  }, []);

  return (
    <AuthContext.Provider value={{ user, loading, login, register, logout }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider');
  return ctx;
}
