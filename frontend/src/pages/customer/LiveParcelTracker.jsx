import { useEffect, useMemo, useState } from 'react';
import {
  Truck,
  Ship,
  Plane,
  Calendar,
  Clock,
  CheckCircle2,
  Crosshair,
  Navigation,
  ArrowRight,
  Share2,
  Check,
  Bell,
  Mail,
  MessageSquare
} from 'lucide-react';
import Global3DMap from '../../components/map/Global3DMap';
import StatusBadge from '../../components/common/StatusBadge';
import DelayRiskCard from '../../components/common/DelayRiskCard';
import RouteEndpointsCard from '../../components/common/RouteEndpointsCard';
import { shipmentService } from '../../services/shipmentService';
import { notificationService } from '../../services/notificationService';
import { trackingService } from '../../services/trackingService';
import { useSignalR } from '../../context/SignalRContext';
import {
  extractApiError,
  validateAvailabilityWindow,
  validateFutureDate
} from '../../utils/validation';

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

export default function LiveParcelTracker({ shipment, onUpdated }) {
  const { transports, notifications: liveNotifications, ingestVehicle } = useSignalR();
  const [availability, setAvailability] = useState(shipment?.customerAvailability || '');
  const [rescheduleDate, setRescheduleDate] = useState('');
  const [savedMsg, setSavedMsg] = useState('');
  const [prefError, setPrefError] = useState('');
  const [isLocked, setIsLocked] = useState(true);
  const [copiedLink, setCopiedLink] = useState(false);
  const [notificationHistory, setNotificationHistory] = useState([]);

  useEffect(() => {
    setAvailability(shipment?.customerAvailability || '');
  }, [shipment?.id, shipment?.customerAvailability]);

  useEffect(() => {
    let cancelled = false;
    if (!shipment?.id) return undefined;
    notificationService
      .getForShipment(shipment.id)
      .then((rows) => {
        if (!cancelled) setNotificationHistory(Array.isArray(rows) ? rows : []);
      })
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, [shipment?.id, shipment?.status]);

  const mergedNotifications = useMemo(() => {
    if (!shipment?.id) return [];
    const byId = new Map();
    for (const item of notificationHistory) {
      byId.set(item.id, item);
    }
    for (const item of liveNotifications || []) {
      if (item.shipmentId === shipment.id) {
        byId.set(item.id, item);
      }
    }
    return Array.from(byId.values()).sort(
      (a, b) => new Date(b.sentAt).getTime() - new Date(a.sentAt).getTime()
    );
  }, [notificationHistory, liveNotifications, shipment?.id]);

  const activeLeg =
    shipment?.legs?.find((l) => l.status === 'EnRoute' || l.status === 'Delayed') ||
    shipment?.legs?.[shipment.legs.length - 1] ||
    null;

  const liveCarrier = useMemo(
    () => transports.find((t) => t.id === activeLeg?.transportId) || null,
    [transports, activeLeg?.transportId]
  );

  useEffect(() => {
    const id = activeLeg?.transportId;
    if (!id) return undefined;
    let cancelled = false;
    const syncFull = () => {
      trackingService
        .getTransportById(id)
        .then((dto) => {
          if (!cancelled && dto) ingestVehicle(dto);
        })
        .catch(() => {});
    };
    syncFull();
    const timer = setInterval(syncFull, 6000);
    return () => {
      cancelled = true;
      clearInterval(timer);
    };
  }, [activeLeg?.transportId, ingestVehicle]);

  if (!shipment) return null;

  const handleSaveAvailability = async (e) => {
    e.preventDefault();
    setSavedMsg('');
    setPrefError('');
    const errMsg = validateAvailabilityWindow(availability);
    if (errMsg) {
      setPrefError(errMsg);
      return;
    }
    try {
      const updated = await shipmentService.updateAvailability(shipment.id, availability.trim());
      onUpdated(updated);
      setSavedMsg('Delivery availability saved.');
    } catch (err) {
      setPrefError(extractApiError(err, 'Unable to save availability window.'));
    }
  };

  const handleReschedule = async (e) => {
    e.preventDefault();
    setSavedMsg('');
    setPrefError('');
    const dateErr = validateFutureDate(rescheduleDate);
    if (dateErr) {
      setPrefError(dateErr);
      return;
    }
    try {
      const updated = await shipmentService.requestReschedule(
        shipment.id,
        new Date(rescheduleDate).toISOString(),
        availability.trim() || null
      );
      onUpdated(updated);
      setSavedMsg('Reschedule request sent to dispatch.');
    } catch (err) {
      setPrefError(extractApiError(err, 'Unable to request reschedule.'));
    }
  };

  const handleCopyShareLink = async () => {
    const shareUrl = `${window.location.origin}/track/${encodeURIComponent(shipment.trackingId)}`;
    try {
      await navigator.clipboard.writeText(shareUrl);
      setCopiedLink(true);
      setTimeout(() => setCopiedLink(false), 2500);
    } catch {
      window.open(shareUrl, '_blank', 'noopener');
    }
  };

  const carrierProgress = Math.min(100, Math.max(0, Number(liveCarrier?.progressPercent ?? 0)));

  return (
    <div className="lg:h-full grid grid-cols-1 lg:grid-cols-12 gap-5">
      {/* Left: Summary, Active Carrier Telemetry, Timeline, ML.NET Card & Delivery Preferences */}
      <div className="lg:col-span-5 lg:h-full lg:overflow-y-auto pr-1 space-y-4">
        <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
          <div className="flex items-center justify-between gap-2">
            <div>
              <p className="text-xs text-[#A1A1AA]">Tracking Number</p>
              <h2 className="text-base font-semibold text-[#FFB500]">{shipment.trackingId}</h2>
            </div>
            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={handleCopyShareLink}
                className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-[#1C1C20] border border-[#27272A] hover:border-[#FFB500] text-[11px] font-medium text-[#FAFAFA]"
              >
                {copiedLink ? (
                  <>
                    <Check className="w-3 h-3 text-[#4ADE80]" />
                    <span className="text-[#4ADE80]">Link Copied</span>
                  </>
                ) : (
                  <>
                    <Share2 className="w-3 h-3 text-[#FFB500]" />
                    <span>Share Link</span>
                  </>
                )}
              </button>
              <StatusBadge status={shipment.status} />
            </div>
          </div>

          <div className="text-xs text-[#D4D4D8] flex items-center justify-between pt-2 border-t border-[#27272A]">
            <span className="inline-flex items-center gap-1.5">
              {shipment.originName}
              <ArrowRight className="w-3 h-3 text-[#FFB500]" />
              {shipment.destinationName}
            </span>
            <span className="tabular-nums font-medium">{shipment.weightKg} kg</span>
          </div>

          <div className="text-xs text-[#A1A1AA] flex items-center gap-1.5">
            <Clock className="w-3.5 h-3.5 text-[#FFB500]" />
            <span>
              Estimated Delivery:{' '}
              <strong className="text-[#FAFAFA]">
                {new Date(shipment.estimatedDeliveryUtc).toLocaleString()}
              </strong>
            </span>
          </div>
        </div>

        {/* Live Active Carrier Status */}
        {activeLeg && (
          <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-1.5 text-xs font-semibold text-[#FAFAFA]">
                <Navigation className="w-3.5 h-3.5 text-[#38BDF8]" />
                <span>Active Carrier · {activeLeg.transportCallsign}</span>
              </div>
              <StatusBadge status={liveCarrier?.status || activeLeg.status} />
            </div>

            <RouteEndpointsCard
              originName={liveCarrier?.originName || activeLeg.originName}
              destinationName={liveCarrier?.destinationName || activeLeg.destName}
            />

            <div className="w-full h-1.5 bg-[#1C1C20] rounded-full overflow-hidden">
              <div
                className="h-full bg-[#38BDF8] transition-all duration-300"
                style={{ width: `${Math.max(2, carrierProgress)}%` }}
              />
            </div>

            <div className="grid grid-cols-3 gap-2 text-xs">
              <div>
                <p className="text-[#71717A]">Speed</p>
                <p className="font-semibold text-[#FAFAFA] tabular-nums">
                  {liveCarrier ? `${liveCarrier.speedKmh} km/h` : '—'}
                </p>
              </div>
              <div>
                <p className="text-[#71717A]">Remaining</p>
                <p className="font-semibold text-[#FAFAFA] tabular-nums">
                  {liveCarrier?.remainingDistanceKm != null ? `${liveCarrier.remainingDistanceKm} km` : '—'}
                </p>
              </div>
              <div>
                <p className="text-[#71717A]">Leg ETA</p>
                <p className="font-semibold text-[#FAFAFA] tabular-nums">
                  {formatEtaDuration(liveCarrier?.estimatedMinutesRemaining)}
                </p>
              </div>
            </div>
          </div>
        )}

        {/* Multi-Modal Leg Timeline */}
        <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
          <h3 className="text-xs font-semibold text-[#FAFAFA]">Multi-Modal Journey</h3>
          <div className="space-y-3">
            {shipment.legs.map((leg) => {
              const Icon =
                leg.transportType === 'Flight'
                  ? Plane
                  : leg.transportType === 'Ship'
                    ? Ship
                    : Truck;
              return (
                <div
                  key={leg.id}
                  className="p-3 rounded-lg bg-[#0A0A0B] border border-[#27272A] flex items-start gap-3"
                >
                  <div className="w-8 h-8 rounded-lg bg-[#141416] border border-[#27272A] flex items-center justify-center shrink-0 text-[#FFB500]">
                    <Icon className="w-4 h-4" />
                  </div>
                  <div className="min-w-0 flex-1">
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-xs font-semibold text-[#FAFAFA]">
                        Leg {leg.legOrder} · {leg.transportCallsign}
                      </span>
                      <StatusBadge status={leg.status} />
                    </div>
                    <p className="text-xs text-[#A1A1AA] mt-0.5">
                      {leg.originName} → {leg.destName}
                    </p>
                  </div>
                </div>
              );
            })}
          </div>
        </div>

        <DelayRiskCard prediction={shipment.latestPrediction} />

        {/* Availability & Reschedule */}
        <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
          <div className="flex items-center gap-1.5 text-xs font-semibold text-[#FAFAFA]">
            <Calendar className="w-3.5 h-3.5 text-[#FFB500]" />
            <span>Delivery Preferences</span>
          </div>

          {savedMsg && (
            <div className="p-2.5 rounded-lg bg-[#052E16] border border-[#14532D] text-xs text-[#4ADE80] flex items-center gap-1.5">
              <CheckCircle2 className="w-3.5 h-3.5" />
              {savedMsg}
            </div>
          )}

          {prefError && (
            <div className="p-2.5 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-xs text-[#FCA5A5]">
              {prefError}
            </div>
          )}

          <form onSubmit={handleSaveAvailability} className="flex gap-2">
            <input
              type="text"
              maxLength={160}
              value={availability}
              onChange={(e) => setAvailability(e.target.value)}
              placeholder="e.g. Weekdays 14:00 - 18:00"
              className="flex-1 px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
            />
            <button
              type="submit"
              className="px-3 py-2 rounded-lg bg-[#1C1C20] border border-[#27272A] hover:border-[#FFB500] text-[#FAFAFA] text-xs font-medium"
            >
              Save Window
            </button>
          </form>

          <form onSubmit={handleReschedule} className="flex gap-2">
            <input
              type="datetime-local"
              min={new Date(Date.now() + 60000).toISOString().slice(0, 16)}
              value={rescheduleDate}
              onChange={(e) => setRescheduleDate(e.target.value)}
              className="flex-1 px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
            />
            <button
              type="submit"
              className="px-3 py-2 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold hover:bg-[#E5A200]"
            >
              Reschedule
            </button>
          </form>
        </div>

        {/* Shipment Notification History (Email / SMS / In-App) */}
        <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-1.5 text-xs font-semibold text-[#FAFAFA]">
              <Bell className="w-3.5 h-3.5 text-[#FFB500]" />
              <span>Notification History</span>
            </div>
            <span className="text-[11px] text-[#71717A] tabular-nums">
              {mergedNotifications.length} events
            </span>
          </div>

          {mergedNotifications.length === 0 ? (
            <p className="text-xs text-[#71717A]">
              No dispatch alerts or email/SMS updates logged yet for {shipment.trackingId}.
            </p>
          ) : (
            <div className="space-y-2 max-h-52 overflow-y-auto pr-1">
              {mergedNotifications.map((n) => {
                const ChannelIcon =
                  n.channel === 'Email' ? Mail : n.channel === 'SMS' ? MessageSquare : Bell;
                return (
                  <div
                    key={n.id}
                    className="p-2.5 rounded-lg bg-[#0A0A0B] border border-[#27272A] space-y-1 text-xs"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="inline-flex items-center gap-1.5 font-medium text-[#FAFAFA]">
                        <ChannelIcon className="w-3 h-3 text-[#FFB500]" />
                        {n.eventType}
                      </span>
                      <span className="text-[10px] px-1.5 py-0.5 rounded bg-[#1C1C20] border border-[#27272A] text-[#A1A1AA]">
                        {n.channel}
                      </span>
                    </div>
                    <p className="text-[11px] text-[#D4D4D8] leading-snug">{n.message}</p>
                    <p className="text-[10px] text-[#71717A]">
                      {new Date(n.sentAt).toLocaleString()}
                    </p>
                  </div>
                );
              })}
            </div>
          )}
        </div>
      </div>

      {/* Right: Isolated Live Map following ONLY this shipment's active vehicle */}
      <div className="lg:col-span-7 relative bg-[#141416] border border-[#27272A] rounded-[12px] overflow-hidden h-[52vh] min-h-[300px] lg:h-full lg:min-h-0">
        <button
          type="button"
          onClick={() => setIsLocked((v) => !v)}
          className={`absolute top-3 left-3 z-10 inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold border transition-colors ${
            isLocked
              ? 'bg-[#FFB500] text-[#0A0A0B] border-[#FFB500]'
              : 'bg-[#141416] text-[#FAFAFA] border-[#27272A] hover:border-[#FFB500]'
          }`}
        >
          <Crosshair className="w-3.5 h-3.5" />
          {isLocked ? 'Following Active Vehicle' : 'Re-Lock Vehicle'}
        </button>

        <Global3DMap
          selectedTransportId={activeLeg?.transportId || null}
          followTransportId={isLocked ? activeLeg?.transportId || null : null}
          onBreakFollow={() => setIsLocked(false)}
          activeRoute={activeLeg?.routePolyline || liveCarrier?.activeRoute || null}
          alternativeRoute={activeLeg?.alternativeRoute || liveCarrier?.alternativeRoute || null}
          showAlternativeRoute={shipment.status === 'Delayed'}
          filterTransportIds={activeLeg ? [activeLeg.transportId] : []}
          hideBackgroundRoutes={true}
          initialCenter={
            liveCarrier
              ? [liveCarrier.lng, liveCarrier.lat]
              : activeLeg
                ? [activeLeg.originLng, activeLeg.originLat]
                : [20, 25]
          }
          initialZoom={activeLeg ? 15 : 2}
          followZoom={15}
        />
      </div>
    </div>
  );
}
