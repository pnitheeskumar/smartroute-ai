import { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import {
  Truck,
  Ship,
  Plane,
  Clock,
  Crosshair,
  Navigation,
  ArrowRight,
  Search,
  PackageCheck,
  ShieldCheck
} from 'lucide-react';
import Global3DMap from '../../components/map/Global3DMap';
import StatusBadge from '../../components/common/StatusBadge';
import DelayRiskCard from '../../components/common/DelayRiskCard';
import RouteEndpointsCard from '../../components/common/RouteEndpointsCard';
import { shipmentService } from '../../services/shipmentService';
import { validateTrackingId } from '../../utils/validation';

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

export default function PublicTrack() {
  const { trackingId: paramId } = useParams();
  const navigate = useNavigate();
  const [inputId, setInputId] = useState(paramId || 'SR-2026-8841');
  const [shipment, setShipment] = useState(null);
  const [loading, setLoading] = useState(Boolean(paramId));
  const [error, setError] = useState('');
  const [isLocked, setIsLocked] = useState(true);

  useEffect(() => {
    if (paramId) setInputId(paramId);
  }, [paramId]);

  useEffect(() => {
    if (!paramId) {
      setShipment(null);
      setLoading(false);
      return undefined;
    }

    let cancelled = false;
    setLoading(true);
    setError('');

    const fetchPublic = () => {
      shipmentService
        .getPublicByTrackingId(paramId)
        .then((data) => {
          if (!cancelled) {
            setShipment(data);
            setError('');
            setLoading(false);
          }
        })
        .catch(() => {
          if (!cancelled) {
            setShipment(null);
            setError(`No parcel found with tracking ID "${paramId}".`);
            setLoading(false);
          }
        });
    };

    fetchPublic();
    const timer = setInterval(fetchPublic, 3000);
    return () => {
      cancelled = true;
      clearInterval(timer);
    };
  }, [paramId]);

  const handleSearch = (e) => {
    e.preventDefault();
    const validationErr = validateTrackingId(inputId);
    if (validationErr) {
      setShipment(null);
      setError(validationErr);
      return;
    }
    const trimmed = inputId.trim().toUpperCase();
    setError('');
    navigate(`/track/${encodeURIComponent(trimmed)}`);
  };

  const activeLeg = useMemo(() => {
    if (!shipment?.legs?.length) return null;
    return (
      shipment.legs.find((l) => l.status === 'EnRoute' || l.status === 'Delayed') ||
      shipment.legs[shipment.legs.length - 1]
    );
  }, [shipment]);

  const carrier = shipment?.activeCarrier || null;
  const standaloneTelemetry = useMemo(() => (carrier ? [carrier] : []), [carrier]);
  const filterTransportIds = useMemo(() => {
    if (carrier?.id) return [carrier.id];
    if (activeLeg?.transportId) return [activeLeg.transportId];
    return [];
  }, [carrier?.id, activeLeg?.transportId]);

  const carrierProgress = Math.min(100, Math.max(0, Number(carrier?.progressPercent ?? 0)));

  return (
    <div className="min-h-screen lg:h-screen bg-[#0A0A0B] text-[#FAFAFA] flex flex-col lg:overflow-hidden">
      {/* Public Top Bar */}
      <header className="shrink-0 border-b border-[#27272A] bg-[#141416] px-4 lg:px-6 py-3 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2.5">
          <div className="w-8 h-8 rounded-lg bg-[#FFB500] text-[#0A0A0B] flex items-center justify-center font-bold text-sm">
            SR
          </div>
          <div>
            <p className="text-sm font-semibold text-[#FAFAFA] leading-tight">
              SmartRoute AI · Public Parcel Tracker
            </p>
            <p className="text-[11px] text-[#71717A] flex items-center gap-1">
              <ShieldCheck className="w-3 h-3 text-[#4ADE80]" />
              Live GPS & ML.NET ETA · Zero-PII Guest View
            </p>
          </div>
        </div>

        <form onSubmit={handleSearch} className="flex items-center gap-2 flex-1 max-w-md">
          <div className="relative flex-1">
            <Search className="w-3.5 h-3.5 text-[#71717A] absolute left-3 top-1/2 -translate-y-1/2" />
            <input
              type="text"
              value={inputId}
              onChange={(e) => setInputId(e.target.value)}
              placeholder="Enter Tracking ID (e.g. SR-2026-8841)"
              className="w-full pl-9 pr-3 py-1.5 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
            />
          </div>
          <button
            type="submit"
            className="px-3.5 py-1.5 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold hover:bg-[#E5A200]"
          >
            Track
          </button>
        </form>

        <Link
          to="/login"
          className="px-3 py-1.5 rounded-lg bg-[#1C1C20] border border-[#27272A] hover:border-[#FFB500] text-xs font-medium text-[#FAFAFA]"
        >
          Customer / Operator Sign In
        </Link>
      </header>

      <main className="flex-1 min-h-0 p-4 lg:p-6 overflow-y-auto lg:overflow-hidden">
        {!paramId ? (
          <div className="max-w-lg mx-auto mt-16 bg-[#141416] border border-[#27272A] rounded-[12px] p-6 text-center space-y-3">
            <PackageCheck className="w-10 h-10 text-[#FFB500] mx-auto" />
            <h1 className="text-base font-semibold">Track Any SmartRoute Parcel Live</h1>
            <p className="text-xs text-[#A1A1AA]">
              Enter a tracking number above (for example <span className="text-[#FFB500]">SR-2026-8841</span>) to follow its assigned carrier in real time without signing in.
            </p>
          </div>
        ) : loading ? (
          <div className="h-[520px] flex items-center justify-center text-xs text-[#A1A1AA]">
            Connecting to live carrier telemetry for {paramId}...
          </div>
        ) : error ? (
          <div className="max-w-md mx-auto mt-16 bg-[#141416] border border-[#7F1D1D] rounded-[12px] p-5 text-center space-y-2">
            <p className="text-sm font-semibold text-[#F87171]">Tracking Lookup Failed</p>
            <p className="text-xs text-[#A1A1AA]">{error}</p>
          </div>
        ) : (
          shipment && (
            <div className="lg:h-full max-w-7xl mx-auto grid grid-cols-1 lg:grid-cols-12 gap-5">
              {/* Left Column: Shipment Summary, Live Carrier & Leg Timeline */}
              <div className="lg:col-span-5 lg:h-full lg:overflow-y-auto pr-1 space-y-4">
                <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
                  <div className="flex items-center justify-between gap-2">
                    <div>
                      <p className="text-xs text-[#A1A1AA]">Tracking Number</p>
                      <h2 className="text-base font-semibold text-[#FFB500]">
                        {shipment.trackingId}
                      </h2>
                    </div>
                    <StatusBadge status={shipment.status} />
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

                {activeLeg && (
                  <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
                    <div className="flex items-center justify-between">
                      <div className="flex items-center gap-1.5 text-xs font-semibold text-[#FAFAFA]">
                        <Navigation className="w-3.5 h-3.5 text-[#38BDF8]" />
                        <span>Active Carrier · {activeLeg.transportCallsign}</span>
                      </div>
                      <StatusBadge status={carrier?.status || activeLeg.status} />
                    </div>

                    <RouteEndpointsCard
                      originName={carrier?.originName || activeLeg.originName}
                      destinationName={carrier?.destinationName || activeLeg.destName}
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
                          {carrier ? `${carrier.speedKmh} km/h` : '—'}
                        </p>
                      </div>
                      <div>
                        <p className="text-[#71717A]">Remaining</p>
                        <p className="font-semibold text-[#FAFAFA] tabular-nums">
                          {carrier ? `${carrier.remainingDistanceKm} km` : '—'}
                        </p>
                      </div>
                      <div>
                        <p className="text-[#71717A]">Leg ETA</p>
                        <p className="font-semibold text-[#FAFAFA] tabular-nums">
                          {formatEtaDuration(carrier?.estimatedMinutesRemaining)}
                        </p>
                      </div>
                    </div>
                  </div>
                )}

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
              </div>

              {/* Right Column: Live Isolated Map */}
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
                  standaloneTelemetry={standaloneTelemetry}
                  selectedTransportId={carrier?.id || activeLeg?.transportId || null}
                  followTransportId={
                    isLocked ? carrier?.id || activeLeg?.transportId || null : null
                  }
                  onBreakFollow={() => setIsLocked(false)}
                  activeRoute={activeLeg?.routePolyline || carrier?.activeRoute || null}
                  alternativeRoute={activeLeg?.alternativeRoute || carrier?.alternativeRoute || null}
                  showAlternativeRoute={shipment.status === 'Delayed'}
                  filterTransportIds={filterTransportIds}
                  hideBackgroundRoutes={true}
                  initialCenter={
                    carrier
                      ? [carrier.lng, carrier.lat]
                      : activeLeg
                        ? [activeLeg.originLng, activeLeg.originLat]
                        : [20, 25]
                  }
                  initialZoom={activeLeg ? 15 : 2}
                  followZoom={15}
                />
              </div>
            </div>
          )
        )}
      </main>
    </div>
  );
}
