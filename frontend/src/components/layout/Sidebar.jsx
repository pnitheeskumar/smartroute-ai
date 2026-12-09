import { NavLink } from 'react-router-dom';
import {
  Globe,
  Package,
  Users,
  BarChart3,
  Route,
  MapPin,
  LogOut,
  Shield,
  X
} from 'lucide-react';
import { useAuth } from '../../context/AuthContext';

const ROLE_NAV = {
  Admin: [
    { to: '/admin', label: 'Fleet Command', icon: Globe, end: true },
    { to: '/admin/shipments', label: 'Shipments', icon: Package },
    { to: '/admin/operators', label: 'Fleet & Operators', icon: Users },
    { to: '/admin/analytics', label: 'Analytics', icon: BarChart3 }
  ],
  Driver: [{ to: '/driver', label: 'Dispatch & Route', icon: Route, end: true }],
  Customer: [{ to: '/customer', label: 'Track Shipment', icon: MapPin, end: true }]
};

export default function Sidebar({ mobileOpen = false, onClose }) {
  const { user, logout } = useAuth();
  const items = ROLE_NAV[user?.role] || [];

  const content = (
    <aside className="w-60 h-full bg-[#0A0A0B] text-[#FAFAFA] flex flex-col shrink-0 border-r border-[#27272A]">
      {/* Brand */}
      <div className="h-14 px-4 flex items-center justify-between gap-2.5 border-b border-[#27272A]">
        <div className="flex items-center gap-2.5 min-w-0">
          <div className="w-8 h-8 rounded-lg bg-[#FFB500] flex items-center justify-center shrink-0">
            <Shield className="w-4 h-4 text-[#0A0A0B]" />
          </div>
          <div className="min-w-0">
            <p className="text-sm font-semibold tracking-tight leading-none text-[#FAFAFA]">
              SmartRoute <span className="text-[#FFB500]">AI</span>
            </p>
            <p className="text-[11px] text-[#A1A1AA] mt-1 leading-none">{user?.role} Console</p>
          </div>
        </div>
        {onClose && (
          <button
            type="button"
            onClick={onClose}
            className="lg:hidden p-1.5 rounded-lg text-[#A1A1AA] hover:text-white hover:bg-[#141416]"
            aria-label="Close menu"
          >
            <X className="w-4 h-4" />
          </button>
        )}
      </div>

      {/* Navigation */}
      <nav className="flex-1 p-3 space-y-1 overflow-y-auto">
        {items.map((item) => {
          const Icon = item.icon;
          return (
            <NavLink
              key={item.to}
              to={item.to}
              end={item.end}
              onClick={onClose}
              className={({ isActive }) =>
                `flex items-center gap-2.5 px-3 py-2 rounded-lg text-xs font-medium transition-colors ${
                  isActive
                    ? 'bg-[#FFB500] text-[#0A0A0B] font-semibold'
                    : 'text-[#A1A1AA] hover:bg-[#141416] hover:text-[#FAFAFA]'
                }`
              }
            >
              <Icon className="w-4 h-4 shrink-0" />
              <span>{item.label}</span>
            </NavLink>
          );
        })}
      </nav>

      {/* User & Sign Out */}
      <div className="p-3 border-t border-[#27272A] space-y-2">
        <div className="px-2 py-1.5">
          <p className="text-xs font-medium text-[#FAFAFA] truncate">{user?.fullName}</p>
          <p className="text-[11px] text-[#71717A] truncate">{user?.email}</p>
        </div>
        <button
          onClick={logout}
          className="w-full flex items-center gap-2 px-3 py-2 rounded-lg text-xs font-medium text-[#A1A1AA] hover:bg-[#141416] hover:text-[#FAFAFA] transition-colors"
        >
          <LogOut className="w-4 h-4" />
          Sign Out
        </button>
      </div>
    </aside>
  );

  return (
    <>
      <div className="hidden lg:flex h-full">{content}</div>
      {mobileOpen && (
        <div className="fixed inset-0 z-50 lg:hidden flex">
          <div
            className="fixed inset-0 bg-black/60 backdrop-blur-xs"
            onClick={onClose}
          />
          <div className="relative z-10 h-full">{content}</div>
        </div>
      )}
    </>
  );
}
