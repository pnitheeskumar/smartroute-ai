import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Shield, Truck, Package, ArrowRight, Settings, CheckCircle2, AlertCircle, X } from 'lucide-react';
import { useAuth } from '../../context/AuthContext';
import apiClient from '../../services/apiClient';
import {
  getDefaultMobileOrigin,
  getSavedServerOrigin,
  getServerOrigin,
  isNativeApp,
  resetServerOrigin,
  setServerOrigin
} from '../../services/serverConfig';
import { extractApiError, validateEmail, validateServerUrl } from '../../utils/validation';

const DEMO_ACCOUNTS = [
  {
    label: 'Admin Command',
    role: 'Admin',
    email: 'admin@smartroute.ai',
    icon: Shield,
    desc: 'Global 3D fleet, chaos controls & ML.NET'
  },
  {
    label: 'Driver Manifest',
    role: 'Driver',
    email: 'driver@smartroute.ai',
    icon: Truck,
    desc: '2-Opt route optimizer & leg dispatch'
  },
  {
    label: 'Customer Portal',
    role: 'Customer',
    email: 'customer@smartroute.ai',
    icon: Package,
    desc: 'Multi-modal timeline & live ETA'
  }
];

export default function Login() {
  const { login } = useAuth();
  const navigate = useNavigate();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [showServerConfig, setShowServerConfig] = useState(false);
  const [serverUrlInput, setServerUrlInput] = useState(() => getServerOrigin() || getDefaultMobileOrigin());
  const [activeServerOrigin, setActiveServerOrigin] = useState(() => getServerOrigin());
  const [serverStatus, setServerStatus] = useState(null);
  const [testingServer, setTestingServer] = useState(false);
  const nativeApp = isNativeApp();

  const handleSaveServerUrl = (e) => {
    e.preventDefault();
    const urlError = validateServerUrl(serverUrlInput);
    if (urlError) {
      setServerStatus({ ok: false, text: urlError });
      return;
    }
    const updated = setServerOrigin(serverUrlInput);
    setActiveServerOrigin(updated);
    setServerStatus({ ok: true, text: `Saved server: ${updated || 'Default proxy (/api)'}` });
  };

  const handleResetServerUrl = () => {
    const updated = resetServerOrigin();
    setActiveServerOrigin(updated);
    setServerUrlInput(updated || getDefaultMobileOrigin());
    setServerStatus({
      ok: true,
      text: updated ? `Reset to emulator default: ${updated}` : 'Reset to default web proxy (/api)'
    });
  };

  const handleTestConnection = async () => {
    const urlError = validateServerUrl(serverUrlInput);
    if (urlError) {
      setServerStatus({ ok: false, text: urlError });
      return;
    }
    setTestingServer(true);
    setServerStatus(null);
    try {
      const updated = setServerOrigin(serverUrlInput);
      setActiveServerOrigin(updated);
      const { data } = await apiClient.get('/health', { timeout: 6000 });
      setServerStatus({
        ok: true,
        text: `Connected (${data?.service || 'SmartRouteAI.Api'} · ${data?.status || 'healthy'})`
      });
    } catch (err) {
      setServerStatus({
        ok: false,
        text: err.message || 'Could not reach backend /api/health. Check PC IP, port 5000, and firewall.'
      });
    } finally {
      setTestingServer(false);
    }
  };

  const redirectForRole = (role) => {
    if (role === 'Admin') navigate('/admin');
    else if (role === 'Driver') navigate('/driver');
    else navigate('/customer');
  };

  const handleSubmit = async (e) => {
    e.preventDefault();
    setError('');

    const emailErr = validateEmail(email);
    if (emailErr) {
      setError(emailErr);
      return;
    }
    if (!password) {
      setError('Password is required.');
      return;
    }

    setBusy(true);
    try {
      const user = await login(email.trim(), password);
      redirectForRole(user.role);
    } catch (err) {
      setError(extractApiError(err, 'Sign in failed.'));
    } finally {
      setBusy(false);
    }
  };

  const handleDemoLogin = async (demoEmail) => {
    setError('');
    setBusy(true);
    try {
      const user = await login(demoEmail, 'Demo@1234');
      redirectForRole(user.role);
    } catch (err) {
      setError(err.response?.data?.message || 'Demo login failed. Ensure backend API is running.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="min-h-screen bg-[#0A0A0B] flex items-center justify-center p-4">
      <div className="w-full max-w-4xl grid md:grid-cols-2 bg-[#141416] border border-[#27272A] rounded-[12px] overflow-hidden">
        {/* Left: Brand & Quick Demo Access */}
        <div className="bg-[#0E0E10] text-[#FAFAFA] p-8 flex flex-col justify-between gap-6 border-b md:border-b-0 md:border-r border-[#27272A]">
          <div>
            <div className="flex items-center gap-3">
              <div className="w-10 h-10 rounded-lg bg-[#FFB500] flex items-center justify-center shrink-0">
                <Shield className="w-5 h-5 text-[#0A0A0B]" />
              </div>
              <div>
                <h1 className="text-base font-semibold tracking-tight">
                  SmartRoute <span className="text-[#FFB500]">AI</span>
                </h1>
                <p className="text-xs text-[#A1A1AA]">Global Multi-Modal Fleet Command</p>
              </div>
            </div>
            <p className="mt-6 text-sm text-[#D4D4D8] leading-relaxed">
              Autonomous C# multi-agent logistics simulation, WebGL2 3D global mapping, ML.NET
              delay prediction, and 2-Opt TSP route optimization.
            </p>
          </div>

          <div className="space-y-2.5">
            <p className="text-[11px] font-semibold uppercase tracking-wider text-[#FFB500]">
              Quick Demo Access
            </p>
            {DEMO_ACCOUNTS.map((acc) => {
              const Icon = acc.icon;
              return (
                <button
                  key={acc.email}
                  type="button"
                  disabled={busy}
                  onClick={() => handleDemoLogin(acc.email)}
                  className="w-full text-left p-3 rounded-lg bg-[#141416] border border-[#27272A] hover:border-[#FFB500] transition-colors flex items-center justify-between gap-3 disabled:opacity-60"
                >
                  <div className="flex items-center gap-2.5 min-w-0">
                    <Icon className="w-4 h-4 text-[#FFB500] shrink-0" />
                    <div className="min-w-0">
                      <p className="text-xs font-semibold text-[#FAFAFA]">{acc.label}</p>
                      <p className="text-[11px] text-[#A1A1AA] truncate">{acc.desc}</p>
                    </div>
                  </div>
                  <ArrowRight className="w-3.5 h-3.5 text-[#FFB500] shrink-0" />
                </button>
              );
            })}
          </div>
        </div>

        {/* Right: Standard Credentials Form */}
        <div className="p-8 flex flex-col justify-center">
          <div className="flex items-start justify-between gap-3">
            <div>
              <h2 className="text-xl font-semibold text-[#FAFAFA]">Sign in to your account</h2>
              <p className="text-xs text-[#A1A1AA] mt-1">
                Enter your SmartRoute AI credentials or select a demo workspace.
              </p>
            </div>
            <button
              type="button"
              onClick={() => {
                setServerUrlInput(getSavedServerOrigin() || getServerOrigin() || getDefaultMobileOrigin());
                setShowServerConfig((v) => !v);
              }}
              title="Backend Server Settings"
              className="p-2 rounded-lg bg-[#1C1C20] border border-[#27272A] text-[#A1A1AA] hover:text-[#FFB500] hover:border-[#FFB500] transition-colors shrink-0"
            >
              <Settings className="w-4 h-4" />
            </button>
          </div>

          {(nativeApp || activeServerOrigin) && (
            <div className="mt-3 px-3 py-1.5 rounded-lg bg-[#1C1C20] border border-[#27272A] text-[11px] text-[#A1A1AA] flex items-center justify-between gap-2">
              <span className="truncate">
                Backend: <span className="text-[#FFB500] font-mono">{activeServerOrigin || getDefaultMobileOrigin()}</span>
              </span>
              <button
                type="button"
                onClick={() => setShowServerConfig(true)}
                className="text-[#38BDF8] hover:underline shrink-0"
              >
                Change
              </button>
            </div>
          )}

          {showServerConfig && (
            <form
              onSubmit={handleSaveServerUrl}
              className="mt-4 p-3.5 rounded-lg bg-[#0E0E10] border border-[#27272A] space-y-2.5"
            >
              <div className="flex items-center justify-between">
                <span className="text-xs font-semibold text-[#FAFAFA]">Backend Server URL</span>
                <button
                  type="button"
                  onClick={() => setShowServerConfig(false)}
                  className="text-[#A1A1AA] hover:text-white"
                >
                  <X className="w-3.5 h-3.5" />
                </button>
              </div>
              <input
                type="url"
                value={serverUrlInput}
                onChange={(e) => setServerUrlInput(e.target.value)}
                placeholder="http://10.0.2.2:5000"
                className="w-full px-3 py-1.5 text-xs font-mono bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
              />
              <div className="flex flex-wrap gap-1.5">
                <button
                  type="button"
                  onClick={() => setServerUrlInput('http://10.0.2.2:5000')}
                  className="px-2 py-1 rounded bg-[#1C1C20] border border-[#27272A] text-[10px] text-[#D4D4D8] hover:border-[#FFB500]"
                >
                  Emulator (10.0.2.2:5000)
                </button>
                <button
                  type="button"
                  onClick={() => setServerUrlInput('http://192.168.1.10:5000')}
                  className="px-2 py-1 rounded bg-[#1C1C20] border border-[#27272A] text-[10px] text-[#D4D4D8] hover:border-[#FFB500]"
                >
                  Wi-Fi LAN IP
                </button>
                <button
                  type="button"
                  onClick={handleResetServerUrl}
                  className="px-2 py-1 rounded bg-[#1C1C20] border border-[#27272A] text-[10px] text-[#A1A1AA] hover:text-white"
                >
                  Reset
                </button>
              </div>
              <div className="flex items-center gap-2">
                <button
                  type="submit"
                  className="px-3 py-1.5 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold hover:bg-[#E5A200]"
                >
                  Save URL
                </button>
                <button
                  type="button"
                  disabled={testingServer}
                  onClick={handleTestConnection}
                  className="px-3 py-1.5 rounded-lg bg-[#1C1C20] border border-[#27272A] text-xs text-[#FAFAFA] hover:border-[#38BDF8] disabled:opacity-60"
                >
                  {testingServer ? 'Testing...' : 'Test Connection'}
                </button>
              </div>
              {serverStatus && (
                <div
                  className={`flex items-center gap-1.5 text-[11px] ${
                    serverStatus.ok ? 'text-[#4ADE80]' : 'text-[#FCA5A5]'
                  }`}
                >
                  {serverStatus.ok ? (
                    <CheckCircle2 className="w-3.5 h-3.5 shrink-0" />
                  ) : (
                    <AlertCircle className="w-3.5 h-3.5 shrink-0" />
                  )}
                  <span>{serverStatus.text}</span>
                </div>
              )}
            </form>
          )}

          {error && (
            <div className="mt-4 p-3 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-xs text-[#FCA5A5]">
              {error}
            </div>
          )}

          <form onSubmit={handleSubmit} className="mt-6 space-y-4">
            <div>
              <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Email</label>
              <input
                type="email"
                required
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                placeholder="admin@smartroute.ai"
                className="w-full px-3 py-2 text-sm bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
              />
            </div>

            <div>
              <div className="flex items-center justify-between mb-1">
                <label className="block text-xs font-medium text-[#D4D4D8]">Password</label>
                <Link
                  to="/forgot-password"
                  className="text-xs font-medium text-[#FFB500] hover:underline"
                >
                  Forgot password?
                </Link>
              </div>
              <input
                type="password"
                required
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="••••••••"
                className="w-full px-3 py-2 text-sm bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
              />
            </div>

            <button
              type="submit"
              disabled={busy}
              className="w-full py-2.5 px-4 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-sm font-semibold hover:bg-[#E5A200] transition-colors disabled:opacity-60"
            >
              {busy ? 'Authenticating...' : 'Sign In'}
            </button>
          </form>

          <div className="mt-6 text-xs text-[#A1A1AA] text-center space-y-2">
            <p>
              New customer or fleet partner?{' '}
              <Link to="/register" className="font-medium text-[#FFB500] hover:underline">
                Create an account
              </Link>
            </p>
            <p>
              Have a tracking number?{' '}
              <Link to="/track/SR-2026-8841" className="font-medium text-[#38BDF8] hover:underline">
                Track Parcel Without Signing In
              </Link>
            </p>
          </div>
        </div>
      </div>
    </div>
  );
}
