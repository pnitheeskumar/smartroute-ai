import { useEffect, useMemo, useState } from 'react';
import {
  Route,
  Sparkles,
  CheckCircle2,
  Play,
  AlertTriangle,
  Crosshair,
  Navigation,
  Clock,
  ArrowRight,
  Plus,
  X,
  TrendingDown,
  FileCheck2,
  Power,
  ShieldAlert,
  Shuffle
} from 'lucide-react';
import Global3DMap from '../../components/map/Global3DMap';
import StatusBadge from '../../components/common/StatusBadge';
import RouteEndpointsCard from '../../components/common/RouteEndpointsCard';
import { routeOptimizationService } from '../../services/routeOptimizationService';
import { driverService } from '../../services/driverService';
import { trackingService } from '../../services/trackingService';
import { useSignalR } from '../../context/SignalRContext';
import { extractApiError, validateCallsign, validateTextLength } from '../../utils/validation';

const DEFAULT_STOPS = [
  { name: 'Newark Port Hub', lat: 40.684, lng: -74.151 },
  { name: 'Chicago Depot', lat: 41.878, lng: -87.629 },
  { name: 'Pittsburgh Dock', lat: 40.44, lng: -79.995 },
  { name: 'Cleveland Terminal', lat: 41.499, lng: -81.694 },
  { name: 'Allentown Hub', lat: 40.608, lng: -75.49 }
];

const HUB_PRESETS = [
  { name: 'Memphis Air SuperHub', lat: 35.042, lng: -89.976 },
  { name: 'Chicago O-Hare Depot', lat: 41.974, lng: -87.907 },
  { name: 'Pittsburgh Relay Dock', lat: 40.44, lng: -79.995 },
  { name: 'Louisville Worldport', lat: 38.174, lng: -85.736 },
  { name: 'Rotterdam Europort', lat: 51.924, lng: 4.477 },
  { name: 'Dubai Jebel Ali Hub', lat: 24.985, lng: 55.027 },
  { name: 'Singapore Tuas Terminal', lat: 1.295, lng: 103.635 },
  { name: 'Los Angeles Port Yard', lat: 33.74, lng: -118.27 }
];

const DELAY_REASONS = [
  'Highway Corridor Congestion',
  'Port Customs Inspection Hold',
  'Severe Weather Rerouting',
  'Dock Slot Reschedule',
  'Mechanical Safety Check'
];

function buildDefaultStopsForLeg(leg) {
  if (!leg) return DEFAULT_STOPS.slice(1);
  return [
    {
      name: 'Mid-Corridor Relay',
      lat: Number(((leg.originLat + leg.destLat) / 2 + 0.35).toFixed(3)),
      lng: Number(((leg.originLng + leg.destLng) / 2).toFixed(3))
    },
    {
      name: 'Regional Customs Gate',
      lat: Number((leg.destLat - 0.28).toFixed(3)),
      lng: Number((leg.destLng - 0.32).toFixed(3))
    },
    { name: leg.destName, lat: leg.destLat, lng: leg.destLng }
  ];
}

function haversineKm(lat1, lng1, lat2, lng2) {
  const R = 6371;
  const dLat = ((lat2 - lat1) * Math.PI) / 180;
  const dLng = ((lng2 - lng1) * Math.PI) / 180;
  const a =
    Math.sin(dLat / 2) ** 2 +
    Math.cos((lat1 * Math.PI) / 180) * Math.cos((lat2 * Math.PI) / 180) * Math.sin(dLng / 2) ** 2;
  return 2 * R * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
}

function pickRandomHubPair(hubs, mode) {
  if (!hubs || hubs.length < 2) return [hubs?.[0]?.name || '', hubs?.[1]?.name || ''];
  const origin = hubs[Math.floor(Math.random() * hubs.length)];
  const others = hubs.filter((h) => h.name !== origin.name);

  let pool = others;
  if (mode === 'Truck' || mode === 'Rail') {
    const regionalRoad = others.filter(
      (h) => h.region === origin.region && haversineKm(origin.lat, origin.lng, h.lat, h.lng) <= 2500
    );
    const sameRegion = regionalRoad.length ? regionalRoad : others.filter((h) => h.region === origin.region);
    if (sameRegion.length) pool = sameRegion;
  } else if (mode === 'CargoDrone') {
    const shortHop = others.filter((h) => haversineKm(origin.lat, origin.lng, h.lat, h.lng) <= 1200);
    if (shortHop.length) pool = shortHop;
  } else if (mode === 'Ship') {
    const seaRange = others.filter((h) => haversineKm(origin.lat, origin.lng, h.lat, h.lng) >= 250);
    if (seaRange.length) pool = seaRange;
  } else if (mode === 'Flight') {
    const airRange = others.filter((h) => haversineKm(origin.lat, origin.lng, h.lat, h.lng) >= 450);
    if (airRange.length) pool = airRange;
  }

  const dest = pool[Math.floor(Math.random() * pool.length)] || others[0];
  return [origin.name, dest.name];
}

function formatEtaDuration(minutes) {
  if (minutes === undefined || minutes === null || Number.isNaN(minutes)) return '—';
  const totalMin = Math.max(1, Math.round(minutes));
  const hours = Math.floor(totalMin / 60);
  const mins = totalMin % 60;
  return hours > 0 ? `${hours}h ${mins}m` : `${mins} min`;
}

export default function RouteOptimizerMap({
  shipments,
  selectedShipment,
  onSelectShipment,
  onStatusAction
}) {
  const { transports, ingestVehicle } = useSignalR();
  const [optimized, setOptimized] = useState(null);
  const [showAlt, setShowAlt] = useState(false);
  const [optimizing, setOptimizing] = useState(false);
  const [isLocked, setIsLocked] = useState(true);
  const [customStops, setCustomStops] = useState([]);
  const [selectedPreset, setSelectedPreset] = useState(HUB_PRESETS[0].name);
  const [modalMode, setModalMode] = useState(null); // 'pod' | 'delay' | null
  const [podRecipient, setPodRecipient] = useState('Dock Supervisor');
  const [podNote, setPodNote] = useState('');
  const [delayReason, setDelayReason] = useState(DELAY_REASONS[0]);
  const [delayNote, setDelayNote] = useState('');
  const [modalError, setModalError] = useState('');
  const [submittingAction, setSubmittingAction] = useState(false);

  // Driver Shift & Vehicle Launch State
  const [driverMeta, setDriverMeta] = useState({ modes: [], hubs: [], myTransports: [] });
  const [shiftMode, setShiftMode] = useState('Truck');
  const [shiftCallsign, setShiftCallsign] = useState('');
  const [originHub, setOriginHub] = useState('Newark Port, NJ');
  const [destHub, setDestHub] = useState('Chicago Logistics Hub, IL');
  const [activeShiftTransportId, setActiveShiftTransportId] = useState(null);
  const [shiftBusy, setShiftBusy] = useState(false);
  const [shiftFeedback, setShiftFeedback] = useState('');

  useEffect(() => {
    let cancelled = false;
    driverService
      .getMeta()
      .then((meta) => {
        if (cancelled) return;
        setDriverMeta({
          modes: meta?.modes || [],
          hubs: meta?.hubs || [],
          myTransports: meta?.myTransports || []
        });
        if (meta?.myTransports?.length) {
          const activeT = meta.myTransports.find((t) => t.status === 'EnRoute') || meta.myTransports[0];
          setShiftCallsign(activeT.callsign);
          setShiftMode(activeT.type);
        }
      })
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, []);

  const availableHubs = useMemo(() => {
    const filtered = (driverMeta.hubs || []).filter((h) => !h.modes?.length || h.modes.includes(shiftMode));
    return filtered.length >= 2 ? filtered : driverMeta.hubs || [];
  }, [driverMeta.hubs, shiftMode]);

  const waypointPresets = useMemo(
    () => (driverMeta.hubs?.length ? driverMeta.hubs : HUB_PRESETS),
    [driverMeta.hubs]
  );

  useEffect(() => {
    if (availableHubs.length >= 2) {
      const [randOrigin, randDest] = pickRandomHubPair(availableHubs, shiftMode);
      setOriginHub(randOrigin);
      setDestHub(randDest);
    }
  }, [shiftMode, availableHubs]);

  useEffect(() => {
    if (waypointPresets.length && !waypointPresets.some((h) => h.name === selectedPreset)) {
      setSelectedPreset(waypointPresets[0].name);
    }
  }, [waypointPresets]);

  const activeLeg =
    selectedShipment?.legs?.find((l) => l.status !== 'Completed') ||
    selectedShipment?.legs?.[0] ||
    null;

  useEffect(() => {
    setCustomStops(buildDefaultStopsForLeg(activeLeg));
  }, [activeLeg?.id]);

  const driverTransportIds = useMemo(() => {
    const ids = new Set();
    for (const s of shipments) {
      for (const l of s.legs || []) {
        if (l.transportId) ids.add(l.transportId);
      }
    }
    if (activeShiftTransportId) ids.add(activeShiftTransportId);
    for (const mt of driverMeta.myTransports || []) {
      ids.add(mt.id);
    }
    return Array.from(ids);
  }, [shipments, activeShiftTransportId, driverMeta.myTransports]);

  const focusedTransportId = activeShiftTransportId || activeLeg?.transportId || null;

  const liveVehicle = useMemo(
    () => transports.find((t) => t.id === focusedTransportId) || null,
    [transports, focusedTransportId]
  );

  useEffect(() => {
    if (!focusedTransportId) return undefined;
    let cancelled = false;
    const syncFull = () => {
      trackingService
        .getTransportById(focusedTransportId)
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
  }, [focusedTransportId, ingestVehicle]);

  const activeRoute =
    optimized?.primaryPolyline ||
    (activeShiftTransportId ? liveVehicle?.activeRoute : null) ||
    activeLeg?.routePolyline ||
    null;
  const altRoute = optimized?.alternativePolyline || activeLeg?.alternativeRoute || null;

  const handleLaunchShiftVehicle = async (e) => {
    e.preventDefault();
    setShiftFeedback('');
    const callsignErr = validateCallsign(shiftCallsign, { required: false });
    if (callsignErr) {
      setShiftFeedback(callsignErr);
      return;
    }
    if (originHub === destHub) {
      setShiftFeedback('Start hub and destination hub must be different.');
      return;
    }

    setShiftBusy(true);
    try {
      const res = await driverService.startShift({
        mode: shiftMode,
        callsign: shiftCallsign.trim() || null,
        originName: originHub,
        destName: destHub
      });
      const tid = res?.transport?.id;
      if (tid) {
        setActiveShiftTransportId(tid);
        setShiftCallsign(res.transport.callsign);
        setIsLocked(true);
        setShiftFeedback(
          `${res.transport.callsign} (${res.transport.type}) launched via ${res.transport.engine} · live on Fleet Map`
        );
      }
    } catch (err) {
      setShiftFeedback(extractApiError(err, 'Unable to launch vehicle.'));
    } finally {
      setShiftBusy(false);
    }
  };

  const handleEndShiftVehicle = async () => {
    if (!focusedTransportId) return;
    setShiftBusy(true);
    try {
      const res = await driverService.endShift(focusedTransportId);
      setShiftFeedback(`${res.callsign} parked (${res.status}).`);
      setActiveShiftTransportId(null);
    } finally {
      setShiftBusy(false);
    }
  };

  const handleReportHazard = async () => {
    if (!focusedTransportId) return;
    setShiftBusy(true);
    try {
      const modeForHazard = liveVehicle?.type || shiftMode || 'Truck';
      const zone = await driverService.reportIncident({
        transportId: focusedTransportId,
        type: modeForHazard === 'Truck' ? 'TrafficJam' : 'Storm'
      });
      setShiftFeedback(`Incident "${zone.type}" broadcast at live GPS (${zone.centerLat.toFixed(2)}, ${zone.centerLng.toFixed(2)}).`);
    } finally {
      setShiftBusy(false);
    }
  };

  const handleAddPresetStop = () => {
    const preset = waypointPresets.find((h) => h.name === selectedPreset);
    if (!preset) return;
    if (customStops.some((s) => s.name === preset.name)) return;
    setCustomStops((prev) => [...prev, { name: preset.name, lat: preset.lat, lng: preset.lng }]);
  };

  const handleRemoveStop = (index) => {
    setCustomStops((prev) => prev.filter((_, i) => i !== index));
  };

  const handleRunOptimizer = async () => {
    setOptimizing(true);
    try {
      const origin = activeLeg
        ? { name: activeLeg.originName, lat: activeLeg.originLat, lng: activeLeg.originLng }
        : DEFAULT_STOPS[0];

      const stops = customStops.length > 0 ? customStops : buildDefaultStopsForLeg(activeLeg);

      const res = await routeOptimizationService.optimize({
        mode: activeLeg?.transportType || 'Truck',
        origin,
        stops,
        returnToOrigin: false
      });
      setOptimized(res);
    } finally {
      setOptimizing(false);
    }
  };

  const handleConfirmPod = async (e) => {
    e.preventDefault();
    if (!selectedShipment || !activeLeg) return;
    setModalError('');
    const errMsg =
      validateTextLength(podRecipient, 'Receiving dock / signatory', { required: true, min: 2, max: 120 }) ||
      validateTextLength(podNote, 'Delivery notes', { required: false, min: 0, max: 200 });
    if (errMsg) {
      setModalError(errMsg);
      return;
    }

    setSubmittingAction(true);
    try {
      const recipient = podRecipient.trim();
      const note = podNote.trim() ? ` — ${podNote.trim()}` : '';
      await onStatusAction(
        selectedShipment.id,
        activeLeg.id,
        'Completed',
        `POD signed by ${recipient}${note}`
      );
      setModalMode(null);
      setPodNote('');
    } catch (err) {
      setModalError(extractApiError(err, 'Unable to submit proof of delivery.'));
    } finally {
      setSubmittingAction(false);
    }
  };

  const handleConfirmDelay = async (e) => {
    e.preventDefault();
    if (!selectedShipment || !activeLeg) return;
    setModalError('');
    const errMsg = validateTextLength(delayNote, 'Additional context', { required: false, min: 0, max: 200 });
    if (errMsg) {
      setModalError(errMsg);
      return;
    }

    setSubmittingAction(true);
    try {
      const note = delayNote.trim() ? ` — ${delayNote.trim()}` : '';
      await onStatusAction(
        selectedShipment.id,
        activeLeg.id,
        'Delayed',
        `${delayReason}${note}`
      );
      setModalMode(null);
      setDelayNote('');
    } catch (err) {
      setModalError(extractApiError(err, 'Unable to submit delay exception.'));
    } finally {
      setSubmittingAction(false);
    }
  };

  const savingsPct =
    optimized && optimized.unoptimizedDistanceKm > 0
      ? Math.round((optimized.distanceSavedKm / optimized.unoptimizedDistanceKm) * 100)
      : 0;

  const progress = Math.min(100, Math.max(0, Number(liveVehicle?.progressPercent ?? 0)));

  return (
    <div className="h-full grid grid-cols-1 lg:grid-cols-12 gap-4">
      {/* Left Column: Shift Vehicle Launcher, Assigned Manifest, Live Vehicle Telemetry & 2-Opt */}
      <div className="lg:col-span-5 flex flex-col gap-4 overflow-y-auto pr-1">
        {/* Driver Shift & Live Vehicle Launch */}
        <form
          onSubmit={handleLaunchShiftVehicle}
          className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3"
        >
          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-1.5 text-xs font-semibold text-[#FAFAFA]">
              <Power className="w-3.5 h-3.5 text-[#FFB500]" />
              <span>Driver Shift &amp; Vehicle Launch</span>
            </div>
            <div className="flex items-center gap-1.5">
              <button
                type="button"
                onClick={() => {
                  const [randOrigin, randDest] = pickRandomHubPair(availableHubs, shiftMode);
                  if (randOrigin && randDest) {
                    setOriginHub(randOrigin);
                    setDestHub(randDest);
                  }
                }}
                className="inline-flex items-center gap-1 text-[10px] px-2 py-0.5 rounded bg-[#1C1C20] border border-[#27272A] text-[#D4D4D8] hover:border-[#FFB500] hover:text-[#FFB500]"
                title="Randomize Start & Destination Hubs for selected transport mode"
              >
                <Shuffle className="w-3 h-3" />
                Randomize
              </button>
              {liveVehicle && (
                <span className="text-[10px] px-2 py-0.5 rounded bg-[#052E16] border border-[#14532D] text-[#4ADE80] font-medium">
                  {liveVehicle.status}
                </span>
              )}
            </div>
          </div>

          <div className="grid grid-cols-2 gap-2 text-xs">
            <div>
              <label className="block text-[11px] text-[#71717A] mb-1">Transport Mode</label>
              <select
                value={shiftMode}
                onChange={(e) => setShiftMode(e.target.value)}
                className="w-full bg-[#0A0A0B] border border-[#27272A] rounded-lg px-2.5 py-1.5 text-[#FAFAFA] focus:outline-none focus:border-[#FFB500]"
              >
                {(driverMeta.modes.length
                  ? driverMeta.modes
                  : [
                      { key: 'Truck', label: 'Heavy Freight Truck' },
                      { key: 'Ship', label: 'Container Cargo Vessel' },
                      { key: 'Flight', label: 'Long-Haul Cargo Jet' },
                      { key: 'Rail', label: 'Intermodal Freight Rail' },
                      { key: 'CargoDrone', label: 'Autonomous Cargo Drone' }
                    ]
                ).map((m) => (
                  <option key={m.key} value={m.key}>
                    {m.key}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-[11px] text-[#71717A] mb-1">Unit Callsign</label>
              <input
                type="text"
                value={shiftCallsign}
                onChange={(e) => setShiftCallsign(e.target.value)}
                placeholder="Auto or TRK-DRV-01"
                className="w-full bg-[#0A0A0B] border border-[#27272A] rounded-lg px-2.5 py-1.5 text-[#FAFAFA] focus:outline-none focus:border-[#FFB500]"
              />
            </div>
          </div>

          <div className="grid grid-cols-2 gap-2 text-xs">
            <div>
              <label className="block text-[11px] text-[#71717A] mb-1">
                Start Hub ({availableHubs.length} cities)
              </label>
              <select
                value={originHub}
                onChange={(e) => setOriginHub(e.target.value)}
                className="w-full bg-[#0A0A0B] border border-[#27272A] rounded-lg px-2 py-1.5 text-[#FAFAFA] focus:outline-none focus:border-[#FFB500]"
              >
                {availableHubs.map((h) => (
                  <option key={`o-${h.name}`} value={h.name}>
                    {h.name}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-[11px] text-[#71717A] mb-1">
                Destination Hub ({availableHubs.length} cities)
              </label>
              <select
                value={destHub}
                onChange={(e) => setDestHub(e.target.value)}
                className="w-full bg-[#0A0A0B] border border-[#27272A] rounded-lg px-2 py-1.5 text-[#FAFAFA] focus:outline-none focus:border-[#FFB500]"
              >
                {availableHubs.map((h) => (
                  <option key={`d-${h.name}`} value={h.name}>
                    {h.name}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="submit"
              disabled={shiftBusy}
              className="flex-1 inline-flex items-center justify-center gap-1.5 py-2 px-3 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold hover:bg-[#E5A200] disabled:opacity-60"
            >
              <Play className="w-3.5 h-3.5" />
              {shiftBusy ? 'Syncing...' : 'Start Shift & Go Live'}
            </button>

            {focusedTransportId && (
              <>
                <button
                  type="button"
                  onClick={handleReportHazard}
                  disabled={shiftBusy}
                  className="inline-flex items-center gap-1 py-2 px-2.5 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-[#F87171] text-xs font-medium hover:bg-[#450A0A]"
                  title="Broadcast hazard zone at live GPS"
                >
                  <ShieldAlert className="w-3.5 h-3.5" />
                  Report Hazard
                </button>
                {activeShiftTransportId && (
                  <button
                    type="button"
                    onClick={handleEndShiftVehicle}
                    disabled={shiftBusy}
                    className="py-2 px-2.5 rounded-lg bg-[#1C1C20] border border-[#27272A] text-xs text-[#D4D4D8] hover:border-[#FFB500]"
                  >
                    Park
                  </button>
                )}
              </>
            )}
          </div>

          {shiftFeedback && (
            <p className="text-[11px] text-[#38BDF8] bg-[#0A0A0B] border border-[#27272A] rounded-lg px-2.5 py-1.5">
              {shiftFeedback}
            </p>
          )}
        </form>

        <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
          <div className="flex items-center justify-between">
            <h2 className="text-sm font-semibold text-[#FAFAFA]">Assigned Parcel Queue</h2>
            <span className="text-xs text-[#A1A1AA]">{shipments.length} manifest(s)</span>
          </div>

          {shipments.length === 0 ? (
            <p className="text-xs text-[#A1A1AA]">
              No active legs currently assigned to your operator profile.
            </p>
          ) : (
            <div className="space-y-2">
              {shipments.map((s) => {
                const isSelected = selectedShipment?.id === s.id;
                const leg = s.legs.find((l) => l.status !== 'Completed') || s.legs[0];
                return (
                  <div
                    key={s.id}
                    onClick={() => {
                      onSelectShipment(s);
                      setOptimized(null);
                    }}
                    className={`p-3 rounded-lg border cursor-pointer transition-colors ${
                      isSelected
                        ? 'bg-[#2A1B05] border-[#FFB500]'
                        : 'bg-[#0A0A0B] border-[#27272A] hover:border-[#52525B]'
                    }`}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-xs font-semibold text-[#FFB500]">{s.trackingId}</span>
                      <StatusBadge status={s.status} />
                    </div>
                    <p className="text-xs text-[#E4E4E7] mt-1">
                      {leg
                        ? `${leg.originName} → ${leg.destName}`
                        : `${s.originName} → ${s.destinationName}`}
                    </p>
                    <div className="flex items-center justify-between mt-2 text-[11px] text-[#A1A1AA]">
                      <span>{s.weightKg} kg</span>
                      <span>{leg ? `Leg ${leg.legOrder} · ${leg.transportCallsign}` : '—'}</span>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>

        {/* Live Assigned Vehicle Route & ETA Card */}
        {activeLeg && (
          <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-1.5 text-xs font-semibold text-[#FAFAFA]">
                <Navigation className="w-3.5 h-3.5 text-[#38BDF8]" />
                <span>{liveVehicle?.callsign || activeLeg.transportCallsign} · Route & ETA</span>
              </div>
              <span className="text-[11px] font-semibold text-[#38BDF8] tabular-nums">
                {progress.toFixed(0)}%
              </span>
            </div>

            <RouteEndpointsCard
              originName={liveVehicle?.originName || activeLeg.originName}
              destinationName={liveVehicle?.destinationName || activeLeg.destName}
            />

            <div className="w-full h-1.5 bg-[#1C1C20] rounded-full overflow-hidden">
              <div
                className="h-full bg-[#38BDF8] transition-all duration-300"
                style={{ width: `${Math.max(2, progress)}%` }}
              />
            </div>

            <div className="grid grid-cols-3 gap-2 text-xs">
              <div>
                <p className="text-[#71717A]">Speed</p>
                <p className="font-semibold text-[#FAFAFA] tabular-nums">
                  {liveVehicle ? `${liveVehicle.speedKmh} km/h` : '—'}
                </p>
              </div>
              <div>
                <p className="text-[#71717A]">Remaining</p>
                <p className="font-semibold text-[#FAFAFA] tabular-nums">
                  {liveVehicle?.remainingDistanceKm != null ? `${liveVehicle.remainingDistanceKm} km` : '—'}
                </p>
              </div>
              <div>
                <p className="text-[#71717A] flex items-center gap-1">
                  <Clock className="w-3 h-3 text-[#FFB500]" /> ETA
                </p>
                <p className="font-semibold text-[#FAFAFA] tabular-nums">
                  {formatEtaDuration(liveVehicle?.estimatedMinutesRemaining)}
                </p>
              </div>
            </div>
          </div>
        )}

        {/* Action Bar + 2-Opt Sequence */}
        {selectedShipment && activeLeg && (
          <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
            <div className="flex items-center justify-between">
              <span className="text-xs font-semibold text-[#FAFAFA]">
                Leg {activeLeg.legOrder} Dispatch Actions
              </span>
              <StatusBadge status={activeLeg.status} />
            </div>

            <div className="grid grid-cols-3 gap-2">
              <button
                onClick={() => onStatusAction(selectedShipment.id, activeLeg.id, 'EnRoute')}
                className="flex items-center justify-center gap-1 py-2.5 px-2 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold hover:bg-[#E5A200]"
              >
                <Play className="w-3.5 h-3.5" />
                Start Leg
              </button>
              <button
                onClick={() => {
                  setModalError('');
                  setModalMode('pod');
                }}
                className="flex items-center justify-center gap-1 py-2.5 px-2 rounded-lg bg-[#052E16] text-[#4ADE80] border border-[#14532D] text-xs font-semibold hover:bg-[#064E3B]"
              >
                <CheckCircle2 className="w-3.5 h-3.5" />
                Arrived
              </button>
              <button
                onClick={() => {
                  setModalError('');
                  setModalMode('delay');
                }}
                className="flex items-center justify-center gap-1 py-2.5 px-2 rounded-lg bg-[#3B0A0A] text-[#F87171] border border-[#7F1D1D] text-xs font-medium hover:bg-[#450A0A]"
              >
                <AlertTriangle className="w-3.5 h-3.5" />
                Delay
              </button>
            </div>

            {/* Interactive Multi-Stop Builder */}
            <div className="pt-2 border-t border-[#27272A] space-y-2.5">
              <div className="flex items-center justify-between">
                <span className="text-[11px] font-medium text-[#A1A1AA]">
                  Waypoint Sequence ({customStops.length} stops)
                </span>
                <button
                  type="button"
                  onClick={() => setCustomStops(buildDefaultStopsForLeg(activeLeg))}
                  className="text-[11px] text-[#71717A] hover:text-[#FAFAFA]"
                >
                  Reset
                </button>
              </div>

              <div className="flex flex-wrap gap-1.5">
                {customStops.map((stop, idx) => (
                  <span
                    key={`${stop.name}-${idx}`}
                    className="inline-flex items-center gap-1 px-2 py-1 rounded bg-[#0A0A0B] border border-[#27272A] text-[11px] text-[#E4E4E7]"
                  >
                    <span className="text-[#71717A] tabular-nums">{idx + 1}.</span>
                    <span className="truncate max-w-[140px]">{stop.name}</span>
                    {customStops.length > 1 && (
                      <button
                        type="button"
                        onClick={() => handleRemoveStop(idx)}
                        className="text-[#71717A] hover:text-[#F87171]"
                        aria-label={`Remove ${stop.name}`}
                      >
                        <X className="w-3 h-3" />
                      </button>
                    )}
                  </span>
                ))}
              </div>

              <div className="flex items-center gap-1.5">
                <select
                  value={selectedPreset}
                  onChange={(e) => setSelectedPreset(e.target.value)}
                  className="flex-1 bg-[#0A0A0B] border border-[#27272A] rounded-lg px-2.5 py-1.5 text-xs text-[#FAFAFA] focus:outline-none focus:border-[#FFB500]"
                >
                  {waypointPresets.map((hub) => (
                    <option key={hub.name} value={hub.name}>
                      {hub.name}
                    </option>
                  ))}
                </select>
                <button
                  type="button"
                  onClick={handleAddPresetStop}
                  className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-[#1C1C20] border border-[#27272A] text-xs font-medium text-[#FAFAFA] hover:border-[#FFB500]"
                >
                  <Plus className="w-3.5 h-3.5 text-[#FFB500]" />
                  Add Stop
                </button>
              </div>

              <div className="flex items-center justify-between gap-2 pt-1">
                <button
                  onClick={handleRunOptimizer}
                  disabled={optimizing}
                  className="inline-flex items-center gap-1.5 px-3 py-2 rounded-lg bg-[#F97316] text-[#0A0A0B] text-xs font-semibold hover:bg-[#EA580C] disabled:opacity-60"
                >
                  <Sparkles className="w-3.5 h-3.5" />
                  {optimizing ? 'Optimizing...' : 'Optimize 2-Opt + OSRM'}
                </button>

                {altRoute && (
                  <button
                    onClick={() => setShowAlt((v) => !v)}
                    className={`inline-flex items-center gap-1 px-2.5 py-2 rounded-lg text-xs font-medium border ${
                      showAlt
                        ? 'bg-[#2E1605] text-[#FB923C] border-[#7C2D12]'
                        : 'bg-[#1C1C20] text-[#D4D4D8] border-[#27272A]'
                    }`}
                  >
                    <Route className="w-3.5 h-3.5" />
                    {showAlt ? 'Hide Alt' : 'Alt Route'}
                  </button>
                )}
              </div>

              {optimized && (
                <div className="p-3 rounded-lg bg-[#0A0A0B] border border-[#27272A] space-y-2.5 text-xs">
                  <div className="flex items-center justify-between text-[#FFB500] font-semibold">
                    <span>Engine: {optimized.sourceEngine}</span>
                    <span className="tabular-nums">
                      {optimized.totalDistanceKm} km · {Math.round(optimized.estimatedDurationMinutes)} min
                    </span>
                  </div>

                  {/* Before vs After 2-Opt Comparison */}
                  <div className="grid grid-cols-3 gap-2 p-2 rounded bg-[#141416] border border-[#27272A] text-[11px]">
                    <div>
                      <p className="text-[#71717A]">Unoptimized</p>
                      <p className="font-semibold text-[#A1A1AA] line-through tabular-nums">
                        {optimized.unoptimizedDistanceKm ?? optimized.totalDistanceKm} km
                      </p>
                    </div>
                    <div>
                      <p className="text-[#71717A]">2-Opt Tour</p>
                      <p className="font-semibold text-[#FAFAFA] tabular-nums">
                        {optimized.totalDistanceKm} km
                      </p>
                    </div>
                    <div>
                      <p className="text-[#71717A]">Saved</p>
                      <p className="font-semibold text-[#4ADE80] inline-flex items-center gap-1 tabular-nums">
                        <TrendingDown className="w-3 h-3" />
                        {optimized.distanceSavedKm > 0
                          ? `${optimized.distanceSavedKm} km (${savingsPct}%)`
                          : 'Optimal'}
                      </p>
                    </div>
                  </div>

                  <ol className="space-y-1 text-[#D4D4D8] list-decimal list-inside">
                    {optimized.orderedStops.map((stop, i) => (
                      <li key={i}>{stop.name}</li>
                    ))}
                  </ol>
                </div>
              )}
            </div>
          </div>
        )}
      </div>

      {/* POD & Delay Modals */}
      {modalMode === 'pod' && activeLeg && selectedShipment && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/70 p-4">
          <form
            onSubmit={handleConfirmPod}
            className="w-full max-w-md bg-[#141416] border border-[#27272A] rounded-[12px] p-5 space-y-4"
          >
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2 text-sm font-semibold text-[#FAFAFA]">
                <FileCheck2 className="w-4 h-4 text-[#4ADE80]" />
                <span>Proof of Delivery · {selectedShipment.trackingId}</span>
              </div>
              <button
                type="button"
                onClick={() => setModalMode(null)}
                className="text-[#71717A] hover:text-[#FAFAFA]"
              >
                <X className="w-4 h-4" />
              </button>
            </div>
            <p className="text-xs text-[#A1A1AA]">
              Confirm arrival of Leg {activeLeg.legOrder} ({activeLeg.transportCallsign}) at{' '}
              <span className="text-[#FAFAFA] font-medium">{activeLeg.destName}</span>.
            </p>
            {modalError && (
              <div className="p-2.5 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-xs text-[#FCA5A5]">
                {modalError}
              </div>
            )}
            <div className="space-y-2.5 text-xs">
              <div>
                <label className="block text-[#A1A1AA] mb-1">Receiving Dock / Signatory</label>
                <input
                  type="text"
                  required
                  value={podRecipient}
                  onChange={(e) => setPodRecipient(e.target.value)}
                  className="w-full bg-[#0A0A0B] border border-[#27272A] rounded-lg px-3 py-2 text-[#FAFAFA] focus:outline-none focus:border-[#FFB500]"
                />
              </div>
              <div>
                <label className="block text-[#A1A1AA] mb-1">Delivery Notes (optional)</label>
                <input
                  type="text"
                  placeholder="Seal intact, bay 4 offload"
                  value={podNote}
                  onChange={(e) => setPodNote(e.target.value)}
                  className="w-full bg-[#0A0A0B] border border-[#27272A] rounded-lg px-3 py-2 text-[#FAFAFA] focus:outline-none focus:border-[#FFB500]"
                />
              </div>
            </div>
            <div className="flex items-center justify-end gap-2 pt-1">
              <button
                type="button"
                onClick={() => setModalMode(null)}
                className="px-3 py-2 rounded-lg bg-[#1C1C20] border border-[#27272A] text-xs text-[#D4D4D8]"
              >
                Cancel
              </button>
              <button
                type="submit"
                disabled={submittingAction}
                className="px-4 py-2 rounded-lg bg-[#4ADE80] text-[#0A0A0B] text-xs font-semibold hover:bg-[#22C55E] disabled:opacity-60"
              >
                {submittingAction ? 'Submitting...' : 'Confirm Proof of Delivery'}
              </button>
            </div>
          </form>
        </div>
      )}

      {modalMode === 'delay' && activeLeg && selectedShipment && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/70 p-4">
          <form
            onSubmit={handleConfirmDelay}
            className="w-full max-w-md bg-[#141416] border border-[#27272A] rounded-[12px] p-5 space-y-4"
          >
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2 text-sm font-semibold text-[#FAFAFA]">
                <AlertTriangle className="w-4 h-4 text-[#F87171]" />
                <span>Report Leg Delay · {selectedShipment.trackingId}</span>
              </div>
              <button
                type="button"
                onClick={() => setModalMode(null)}
                className="text-[#71717A] hover:text-[#FAFAFA]"
              >
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="space-y-2 text-xs">
              {modalError && (
                <div className="p-2.5 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-xs text-[#FCA5A5]">
                  {modalError}
                </div>
              )}
              <label className="block text-[#A1A1AA]">Select Primary Delay Exception</label>
              <div className="flex flex-wrap gap-1.5">
                {DELAY_REASONS.map((reason) => (
                  <button
                    key={reason}
                    type="button"
                    onClick={() => setDelayReason(reason)}
                    className={`px-2.5 py-1.5 rounded-lg border text-[11px] font-medium transition-colors ${
                      delayReason === reason
                        ? 'bg-[#3B0A0A] border-[#F87171] text-[#FAFAFA]'
                        : 'bg-[#0A0A0B] border-[#27272A] text-[#A1A1AA] hover:border-[#52525B]'
                    }`}
                  >
                    {reason}
                  </button>
                ))}
              </div>
              <div className="pt-1">
                <label className="block text-[#A1A1AA] mb-1">Additional Operator Context</label>
                <input
                  type="text"
                  placeholder="Expected clearance in 45 min"
                  value={delayNote}
                  onChange={(e) => setDelayNote(e.target.value)}
                  className="w-full bg-[#0A0A0B] border border-[#27272A] rounded-lg px-3 py-2 text-[#FAFAFA] focus:outline-none focus:border-[#FFB500]"
                />
              </div>
            </div>
            <div className="flex items-center justify-end gap-2 pt-1">
              <button
                type="button"
                onClick={() => setModalMode(null)}
                className="px-3 py-2 rounded-lg bg-[#1C1C20] border border-[#27272A] text-xs text-[#D4D4D8]"
              >
                Cancel
              </button>
              <button
                type="submit"
                disabled={submittingAction}
                className="px-4 py-2 rounded-lg bg-[#EF4444] text-white text-xs font-semibold hover:bg-[#DC2626] disabled:opacity-60"
              >
                {submittingAction ? 'Dispatching Alert...' : 'Submit Delay Exception'}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Right Column: Interactive Optimized Route Map */}
      <div className="lg:col-span-7 relative bg-[#141416] border border-[#27272A] rounded-[12px] overflow-hidden min-h-[420px]">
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
          {isLocked ? 'Camera Locked' : 'Lock Camera'}
        </button>

        <Global3DMap
          selectedTransportId={focusedTransportId}
          followTransportId={isLocked ? focusedTransportId : null}
          onBreakFollow={() => setIsLocked(false)}
          activeRoute={activeRoute}
          alternativeRoute={altRoute}
          showAlternativeRoute={showAlt}
          filterTransportIds={driverTransportIds}
          hideBackgroundRoutes={true}
          initialCenter={
            liveVehicle
              ? [liveVehicle.lng, liveVehicle.lat]
              : activeLeg
                ? [activeLeg.originLng, activeLeg.originLat]
                : [-78, 40.5]
          }
          initialZoom={focusedTransportId ? 12.2 : 5}
        />
      </div>
    </div>
  );
}
