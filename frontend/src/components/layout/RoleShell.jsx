import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Crosshair, X } from 'lucide-react';
import Sidebar from './Sidebar';
import TopBar from './TopBar';
import { useSignalR } from '../../context/SignalRContext';
import { useAuth } from '../../context/AuthContext';

export default function RoleShell({ title, subtitle, children, fullBleed = false }) {
  const { delayAlerts } = useSignalR();
  const { user } = useAuth();
  const navigate = useNavigate();
  const [dismissedAt, setDismissedAt] = useState(0);
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false);

  const latestAlert = delayAlerts[0];
  const showBanner =
    latestAlert &&
    latestAlert.receivedAt > dismissedAt &&
    Date.now() - latestAlert.receivedAt < 12000;

  return (
    <div className="h-[100dvh] w-screen flex bg-[#0A0A0B] text-[#FAFAFA] overflow-hidden safe-area-shell">
      <Sidebar mobileOpen={mobileMenuOpen} onClose={() => setMobileMenuOpen(false)} />
      <div className="flex-1 flex flex-col min-w-0 overflow-hidden">
        <TopBar
          title={title}
          subtitle={subtitle}
          onMenuClick={() => setMobileMenuOpen(true)}
        />
        {showBanner && (
          <div className="bg-[#3B0A0A] border-b border-[#7F1D1D] px-4 py-2 text-xs text-[#FCA5A5] flex items-center justify-between gap-3">
            <span className="truncate">
              <strong className="text-[#FFB500]">ML.NET Alert ({latestAlert.callsign}):</strong>{' '}
              {latestAlert.zoneType} impact — {latestAlert.prediction?.delayRiskPercent}% delay risk
              {latestAlert.trackingId ? ` on ${latestAlert.trackingId}` : ''}
            </span>
            <div className="flex items-center gap-2 shrink-0">
              {user?.role === 'Admin' && latestAlert.transportId && (
                <button
                  type="button"
                  onClick={() => navigate(`/admin?focus=${latestAlert.transportId}`)}
                  className="inline-flex items-center gap-1 px-2.5 py-1 rounded bg-[#FFB500] text-[#0A0A0B] text-[11px] font-semibold hover:bg-[#E5A200]"
                >
                  <Crosshair className="w-3 h-3" />
                  Focus Vehicle
                </button>
              )}
              <button
                type="button"
                onClick={() => setDismissedAt(latestAlert.receivedAt)}
                className="p-0.5 text-[#FCA5A5] hover:text-white"
                aria-label="Dismiss alert"
              >
                <X className="w-3.5 h-3.5" />
              </button>
            </div>
          </div>
        )}
        <main className={`flex-1 min-h-0 ${fullBleed ? 'overflow-hidden' : 'overflow-y-auto p-4 lg:p-6'}`}>
          {children}
        </main>
      </div>
    </div>
  );
}
