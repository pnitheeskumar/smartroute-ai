import { useState } from 'react';
import { Bell, Check } from 'lucide-react';
import { useSignalR } from '../../context/SignalRContext';

export default function NotificationBell() {
  const { notifications, markNotificationRead } = useSignalR();
  const [open, setOpen] = useState(false);

  const unreadCount = notifications.filter((n) => !n.isRead).length;

  return (
    <div className="relative">
      <button
        onClick={() => setOpen((v) => !v)}
        className="relative p-2 rounded-lg bg-[#1C1C20] border border-[#27272A] text-[#E4E4E7] hover:border-[#FFB500]"
        aria-label="Notifications"
      >
        <Bell className="w-4 h-4" />
        {unreadCount > 0 && (
          <span className="absolute -top-1 -right-1 min-w-[18px] h-[18px] px-1 rounded-full bg-[#F97316] text-[#0A0A0B] text-[10px] font-bold flex items-center justify-center tabular-nums">
            {unreadCount > 9 ? '9+' : unreadCount}
          </span>
        )}
      </button>

      {open && (
        <div className="absolute right-0 mt-2 w-80 sm:w-96 bg-[#141416] border border-[#27272A] rounded-[12px] shadow-xl z-50 overflow-hidden">
          <div className="px-4 py-3 border-b border-[#27272A] flex items-center justify-between">
            <span className="text-xs font-semibold text-[#FAFAFA]">Notifications & Audit Log</span>
            <span className="text-[11px] text-[#A1A1AA]">{unreadCount} unread</span>
          </div>
          <div className="max-h-80 overflow-y-auto divide-y divide-[#27272A]">
            {notifications.length === 0 ? (
              <p className="p-4 text-xs text-[#A1A1AA]">No notifications yet.</p>
            ) : (
              notifications.slice(0, 20).map((n) => (
                <div
                  key={n.id}
                  className={`p-3 text-xs flex items-start justify-between gap-2 ${
                    n.isRead ? 'bg-[#141416]' : 'bg-[#1C1C20]'
                  }`}
                >
                  <div className="space-y-1 min-w-0">
                    <div className="flex items-center gap-1.5">
                      <span className="px-1.5 py-0.5 rounded text-[10px] font-medium bg-[#0A0A0B] text-[#FFB500] border border-[#27272A]">
                        {n.channel}
                      </span>
                      <span className="font-semibold text-[#FAFAFA]">{n.eventType}</span>
                    </div>
                    <p className="text-[#D4D4D8] leading-relaxed">{n.message}</p>
                    <p className="text-[10px] text-[#71717A]">
                      {new Date(n.sentAt).toLocaleString()}
                    </p>
                  </div>
                  {!n.isRead && (
                    <button
                      onClick={() => markNotificationRead(n.id)}
                      className="p-1 rounded border border-[#27272A] text-[#A1A1AA] hover:text-[#4ADE80] hover:border-[#14532D] shrink-0"
                      title="Mark as read"
                    >
                      <Check className="w-3.5 h-3.5" />
                    </button>
                  )}
                </div>
              ))
            )}
          </div>
        </div>
      )}
    </div>
  );
}
