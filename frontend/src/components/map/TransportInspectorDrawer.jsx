import {
  X,
  Crosshair,
  AlertTriangle,
  Route,
  Truck,
  Ship,
  Plane,
  ShieldCheck,
  Navigation,
  Package,
  MapPin,
  Clock,
  ArrowRight
} from 'lucide-react';
import StatusBadge from '../common/StatusBadge';
import DelayRiskCard from '../common/DelayRiskCard';
import RouteEndpointsCard from '../common/RouteEndpointsCard';

function formatEtaDuration(minutes) {
  if (minutes === undefined || minutes === null || Number.isNaN(minutes)) return '—';
  const totalMin = Math.max(1, Math.round(minutes));
  const days = Math.floor(totalMin / 1440);
  const hours = Math.floor((totalMin % 1440) / 60);
  const mins = totalMin % 60;
  if (days > 0) return `${days}d ${hours}h`;
  if (hours > 0) return `${hours}h ${mins}m`;
  return `${mins} min`;
}

export default function TransportInspectorDrawer({
  transport,
  isOpen,
  onClose,
  isLocked,
  onToggleLock,
  showAltRoute,
  onToggleAltRoute,
  isAdmin = false,
  onInjectIncident
}) {
  if (!isOpen || !transport) return null;

  const ModeIcon =
    transport.type === 'Flight' ? Plane : transport.type === 'Ship' ? Ship : Truck;
  const op = transport.operator;
  const avatarUrl = op
    ? `https://api.dicebear.com/9.x/avataaars/svg?seed=${encodeURIComponent(op.avatarSeed || op.fullName)}`
    : null;

  const progress = Math.min(100, Math.max(0, Number(transport.progressPercent ?? 0)));
  const etaDate = transport.estimatedArrivalUtc
    ? new Date(transport.estimatedArrivalUtc).toLocaleString([], {
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit'
      })
    : '—';

  return (
    <aside className="w-full sm:w-[395px] bg-[#141416] border-l border-[#27272A] h-full flex flex-col overflow-hidden shrink-0 z-20">
      {/* Header */}
      <div className="px-4 py-3.5 border-b border-[#27272A] flex items-center justify-between gap-3">
        <div className="flex items-center gap-2.5 min-w-0">
          <div className="w-9 h-9 rounded-lg bg-[#2A1B05] border border-[#78350F] flex items-center justify-center text-[#FFB500] shrink-0">
            <ModeIcon className="w-4 h-4" />
          </div>
          <div className="min-w-0">
            <div className="flex items-center gap-2">
              <h3 className="text-sm font-semibold text-[#FAFAFA] truncate">{transport.callsign}</h3>
              <StatusBadge status={transport.status} />
            </div>
            <p className="text-xs text-[#A1A1AA] truncate">
              {transport.type} · Reg {transport.registrationId}
            </p>
          </div>
        </div>
        <button
          onClick={onClose}
          className="p-1.5 rounded-lg text-[#A1A1AA] hover:bg-[#1C1C20] hover:text-[#FAFAFA] border border-transparent hover:border-[#27272A]"
          aria-label="Close inspector"
        >
          <X className="w-4 h-4" />
        </button>
      </div>

      {/* Scrollable Body */}
      <div className="flex-1 overflow-y-auto p-4 space-y-4">
        {transport.activeHazardType && (
          <div className="bg-[#3B0A0A] border border-[#7F1D1D] rounded-[12px] p-3 flex items-start gap-2.5">
            <AlertTriangle className="w-4 h-4 text-[#F87171] shrink-0 mt-0.5" />
            <div className="min-w-0">
              <p className="text-xs font-semibold text-[#FCA5A5]">
                Active Corridor Issue · {transport.activeHazardType}
              </p>
              {transport.activeHazardReason && (
                <p className="text-[11px] text-[#FECACA] mt-0.5 leading-snug">
                  {transport.activeHazardReason}
                </p>
              )}
            </div>
          </div>
        )}

        {/* Operator / Driver Summary at Top of Card */}
        {op && (
          <div className="bg-[#1C1C20] border border-[#27272A] rounded-[12px] p-3">
            <div className="flex items-center gap-3">
              <img
                src={avatarUrl}
                alt={op.fullName}
                className="w-11 h-11 rounded-full bg-[#0A0A0B] border border-[#27272A] shrink-0"
              />
              <div className="min-w-0 flex-1">
                <div className="flex items-center justify-between gap-2">
                  <p className="text-sm font-semibold text-[#FAFAFA] truncate">{op.fullName}</p>
                  <span className="inline-flex items-center gap-1 text-[11px] text-[#4ADE80] font-medium shrink-0">
                    <ShieldCheck className="w-3.5 h-3.5" />
                    {op.rating.toFixed(2)}
                  </span>
                </div>
                <p className="text-[11px] text-[#A1A1AA] truncate">
                  {op.roleTitle} · {op.licenseNumber} · {op.experienceYears} yrs exp
                </p>
              </div>
            </div>
          </div>
        )}

        {/* Quick Actions */}
        <div className="grid grid-cols-2 gap-2">
          <button
            onClick={onToggleLock}
            className={`flex items-center justify-center gap-1.5 px-3 py-2 rounded-lg text-xs font-semibold border transition-colors ${
              isLocked
                ? 'bg-[#FFB500] text-[#0A0A0B] border-[#FFB500]'
                : 'bg-[#1C1C20] text-[#FAFAFA] border-[#27272A] hover:border-[#FFB500]'
            }`}
          >
            <Crosshair className="w-3.5 h-3.5" />
            {isLocked ? 'Unlock Camera' : 'Lock Camera'}
          </button>

          <button
            onClick={onToggleAltRoute}
            className={`flex items-center justify-center gap-1.5 px-3 py-2 rounded-lg text-xs font-medium border transition-colors ${
              showAltRoute
                ? 'bg-[#2E1605] text-[#FB923C] border-[#7C2D12]'
                : 'bg-[#1C1C20] text-[#FAFAFA] border-[#27272A] hover:border-[#F97316]'
            }`}
          >
            <Route className="w-3.5 h-3.5" />
            {showAltRoute ? 'Hide Alt Route' : 'Alt Route'}
          </button>

          {isAdmin && (
            <button
              onClick={() => onInjectIncident?.(transport)}
              className="col-span-2 flex items-center justify-center gap-1.5 px-3 py-2 rounded-lg text-xs font-medium bg-[#3B0A0A] text-[#F87171] border border-[#7F1D1D] hover:bg-[#450A0A]"
            >
              <AlertTriangle className="w-3.5 h-3.5" />
              Inject Chaos Incident Here
            </button>
          )}
        </div>

        {/* Route & ETA Card (From -> To, Progress, Distance, Estimated Time) */}
        <div className="bg-[#0A0A0B] border border-[#27272A] rounded-[12px] p-3.5 space-y-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-1.5 text-xs font-semibold text-[#FAFAFA]">
              <MapPin className="w-3.5 h-3.5 text-[#FFB500]" />
              <span>Route & ETA</span>
            </div>
            <span className="text-[11px] font-semibold text-[#38BDF8] tabular-nums">
              {progress.toFixed(0)}% complete
            </span>
          </div>

          {/* From -> To Locations (hover to reveal full route names) */}
          <RouteEndpointsCard
            originName={transport.originName || 'Origin Hub'}
            destinationName={transport.destinationName || 'Destination Hub'}
            bgClass="bg-[#141416]"
          />

          {/* Progress Bar */}
          <div className="w-full h-1.5 bg-[#1C1C20] rounded-full overflow-hidden">
            <div
              className="h-full bg-[#38BDF8] transition-all duration-300"
              style={{ width: `${Math.max(2, progress)}%` }}
            />
          </div>

          {/* Distance & ETA Breakdown */}
          <div className="grid grid-cols-2 gap-2 text-xs pt-1 border-t border-[#27272A]">
            <div>
              <p className="text-[#71717A] flex items-center gap-1">
                <Clock className="w-3 h-3 text-[#FFB500]" /> Est. Remaining
              </p>
              <p className="font-semibold text-[#FAFAFA] tabular-nums mt-0.5">
                {formatEtaDuration(transport.estimatedMinutesRemaining)}
              </p>
            </div>
            <div>
              <p className="text-[#71717A]">Estimated Arrival</p>
              <p className="font-semibold text-[#FAFAFA] tabular-nums mt-0.5">{etaDate}</p>
            </div>
            <div>
              <p className="text-[#71717A]">Remaining Distance</p>
              <p className="font-semibold text-[#D4D4D8] tabular-nums mt-0.5">
                {Number(transport.remainingDistanceKm ?? 0).toLocaleString()} km
              </p>
            </div>
            <div>
              <p className="text-[#71717A]">Total Corridor</p>
              <p className="font-semibold text-[#D4D4D8] tabular-nums mt-0.5">
                {Number(transport.totalDistanceKm ?? 0).toLocaleString()} km
              </p>
            </div>
          </div>
        </div>

        {/* Live Telemetry Grid */}
        <div className="bg-[#0A0A0B] border border-[#27272A] rounded-[12px] p-3.5 space-y-2.5">
          <div className="flex items-center gap-1.5 text-xs font-semibold text-[#FAFAFA]">
            <Navigation className="w-3.5 h-3.5 text-[#38BDF8]" />
            <span>Live Telemetry</span>
          </div>
          <div className="grid grid-cols-2 gap-2 text-xs">
            <div>
              <p className="text-[#71717A]">Speed</p>
              <p className="font-semibold text-[#FAFAFA] tabular-nums">{transport.speedKmh} km/h</p>
            </div>
            <div>
              <p className="text-[#71717A]">Heading</p>
              <p className="font-semibold text-[#FAFAFA] tabular-nums">{transport.heading}°</p>
            </div>
            <div>
              <p className="text-[#71717A]">Coordinates</p>
              <p className="font-medium text-[#D4D4D8] tabular-nums">
                {transport.lat.toFixed(3)}, {transport.lng.toFixed(3)}
              </p>
            </div>
            <div>
              <p className="text-[#71717A]">
                {transport.type === 'Flight' ? 'Altitude' : 'Elevation / Sea'}
              </p>
              <p className="font-semibold text-[#FAFAFA] tabular-nums">{transport.altitudeMeters} m</p>
            </div>
          </div>
        </div>

        {/* Cargo Manifest */}
        <div className="bg-[#1C1C20] border border-[#27272A] rounded-[12px] p-3.5 space-y-2">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-1.5 text-xs font-semibold text-[#FAFAFA]">
              <Package className="w-3.5 h-3.5 text-[#FFB500]" />
              <span>Cargo Manifest</span>
            </div>
            <span className="text-[11px] font-medium text-[#A1A1AA] tabular-nums">
              {Number(transport.cargoWeightKg ?? 450).toLocaleString()} kg load
            </span>
          </div>
          {transport.activeTrackingId ? (
            <div className="flex items-center justify-between text-xs bg-[#0A0A0B] border border-[#27272A] rounded-lg px-3 py-2">
              <span className="font-semibold text-[#FFB500]">{transport.activeTrackingId}</span>
              <span className="text-[#A1A1AA]">Shipment #{transport.activeShipmentId}</span>
            </div>
          ) : (
            <p className="text-xs text-[#A1A1AA]">
              Active corridor patrol — available for immediate multi-modal leg dispatch.
            </p>
          )}
        </div>

        {/* ML.NET Delay Risk */}
        <DelayRiskCard prediction={transport.latestPrediction} />
      </div>
    </aside>
  );
}
