import { Menu, Radio } from 'lucide-react';
import { useSignalR } from '../../context/SignalRContext';
import NotificationBell from './NotificationBell';

export default function TopBar({ title, subtitle, onMenuClick }) {
  const { connected, simState } = useSignalR();

  return (
    <header className="h-14 bg-[#141416] border-b border-[#27272A] px-3 sm:px-4 lg:px-6 flex items-center justify-between gap-3 shrink-0">
      <div className="flex items-center gap-2.5 min-w-0">
        {onMenuClick && (
          <button
            type="button"
            onClick={onMenuClick}
            className="lg:hidden p-2 -ml-1 rounded-lg text-[#A1A1AA] hover:text-[#FAFAFA] hover:bg-[#1C1C20]"
            aria-label="Open navigation menu"
          >
            <Menu className="w-4 h-4" />
          </button>
        )}
        <div className="min-w-0">
          <h1 className="text-sm font-semibold text-[#FAFAFA] truncate">{title}</h1>
          {subtitle && <p className="text-xs text-[#A1A1AA] truncate">{subtitle}</p>}
        </div>
      </div>

      <div className="flex items-center gap-3">
        <div className="hidden sm:flex items-center gap-2 px-2.5 py-1 rounded-full bg-[#1C1C20] border border-[#27272A] text-xs text-[#E4E4E7]">
          <Radio
            className={`w-3.5 h-3.5 ${connected ? 'text-[#4ADE80]' : 'text-[#F87171]'}`}
          />
          <span>{connected ? 'Telemetry Live' : 'Reconnecting'}</span>
          <span className="text-[#52525B]">·</span>
          <span className="font-semibold text-[#FFB500] tabular-nums">{simState.timeMultiplier}x</span>
        </div>
        <NotificationBell />
      </div>
    </header>
  );
}
