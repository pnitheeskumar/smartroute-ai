import { useEffect, useState, useMemo } from 'react';
import { useSearchParams } from 'react-router-dom';
import {
  Truck,
  Ship,
  Plane,
  AlertTriangle,
  Package,
  Activity,
  Search,
  MapPin,
  X,
  ChevronDown,
  Globe,
  Layers
} from 'lucide-react';
import { useSignalR } from '../../context/SignalRContext';
import { adminService } from '../../services/adminService';
import { trackingService } from '../../services/trackingService';
import Global3DMap from '../../components/map/Global3DMap';
import TransportInspectorDrawer from '../../components/map/TransportInspectorDrawer';
import ChaosControls from '../../components/map/ChaosControls';
import StatusBadge from '../../components/common/StatusBadge';
import { TRANSPORT_MODES } from '../../constants/transportModes';

const FALLBACK_PLACES = [
  { name: 'Newark Port, NJ, USA', lat: 40.684, lng: -74.151 },
  { name: 'Chicago Logistics Hub, IL, USA', lat: 41.878, lng: -87.629 },
  { name: 'Los Angeles Port, CA, USA', lat: 33.74, lng: -118.264 },
  { name: 'Mumbai Nhava Sheva Port, India', lat: 18.949, lng: 72.949 },
  { name: 'Pune Chakan Hub, India', lat: 18.52, lng: 73.856 },
  { name: 'Port of Rotterdam, Netherlands', lat: 51.924, lng: 4.477 },
  { name: 'Frankfurt Cargo City, Germany', lat: 50.11, lng: 8.682 },
  { name: 'Suez Canal, Egypt', lat: 30.585, lng: 32.265 },
  { name: 'Singapore Strait, Singapore', lat: 1.26, lng: 103.82 },
  { name: 'Dubai World Central, UAE', lat: 25.253, lng: 55.365 }
];

const REGION_BOOKMARKS = [
  { label: 'Global', lng: 10, lat: 18, zoom: 1.45, pitch: 0 },
  { label: 'N. America', lng: -95, lat: 38, zoom: 3.4, pitch: 15 },
  { label: 'Europe', lng: 10, lat: 49, zoom: 4.2, pitch: 18 },
  { label: 'South Asia', lng: 76, lat: 18, zoom: 4.5, pitch: 18 },
  { label: 'East Asia', lng: 118, lat: 26, zoom: 3.8, pitch: 15 }
];

export default function FleetMap() {
  const {
    transports,
    disruptedSample,
    fleetStats,
    chaosZones,
    updateViewport,
    ingestVehicle
  } = useSignalR();
  const [searchParams, setSearchParams] = useSearchParams();
  const [kpis, setKpis] = useState(null);
  const [selectedId, setSelectedId] = useState(null);
  const [inspectedTransport, setInspectedTransport] = useState(null);
  const [followId, setFollowId] = useState(null);
  const [showAltRoute, setShowAltRoute] = useState(false);
  const [chaosPlacementMode, setChaosPlacementMode] = useState(null);
  const [mapModeFilter, setMapModeFilter] = useState('All');
  const [legendOpen, setLegendOpen] = useState(false);
  const [triageOpen, setTriageOpen] = useState(false);

  // Place Search state
  const [placeQuery, setPlaceQuery] = useState('');
  const [placeResults, setPlaceResults] = useState([]);
  const [searchingPlace, setSearchingPlace] = useState(false);
  const [flyToTarget, setFlyToTarget] = useState(null);

  // Server-Backed Vehicle Search & Filter state (scales across 63,000+ units)
  const [vehiclePanelOpen, setVehiclePanelOpen] = useState(false);
  const [vehicleQuery, setVehicleQuery] = useState('');
  const [vehicleModeFilter, setVehicleModeFilter] = useState('All');
  const [searchResults, setSearchResults] = useState([]);
  const [focusTransportSignal, setFocusTransportSignal] = useState(null);

  useEffect(() => {
    adminService.getKpis().then(setKpis).catch(() => {});
    const timer = setInterval(() => {
      adminService.getKpis().then(setKpis).catch(() => {});
    }, 8000);
    return () => clearInterval(timer);
  }, []);

  // Push modeFilter & selectedId to backend viewport subscription
  useEffect(() => {
    updateViewport({ modeFilter: mapModeFilter, selectedId });
  }, [mapModeFilter, selectedId, updateViewport]);

  // Fetch full route + operator + fresh ML prediction whenever a specific unit is selected
  useEffect(() => {
    let cancelled = false;
    if (!selectedId) {
      setInspectedTransport(null);
      return undefined;
    }
    trackingService
      .getTransportById(selectedId)
      .then((detail) => {
        if (!cancelled && detail) {
          setInspectedTransport(detail);
          ingestVehicle(detail);
          setFocusTransportSignal((prev) =>
            prev?.id === detail.id ? prev : { id: detail.id, ts: Date.now() }
          );
        }
      })
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, [selectedId, ingestVehicle]);

  // Instant backend search across all live fleet vehicles
  useEffect(() => {
    if (!vehiclePanelOpen) return undefined;
    let cancelled = false;
    const t = setTimeout(() => {
      trackingService
        .searchFleet(vehicleQuery, vehicleModeFilter, 50)
        .then((rows) => {
          if (!cancelled) setSearchResults(Array.isArray(rows) ? rows : []);
        })
        .catch(() => {});
    }, 120);
    return () => {
      cancelled = true;
      clearTimeout(t);
    };
  }, [vehiclePanelOpen, vehicleQuery, vehicleModeFilter]);

  // Support jumping directly to a transport via ?focus=<id> (e.g. from Shipments, Operators, or Alert Banner)
  useEffect(() => {
    const focusParam = searchParams.get('focus');
    if (!focusParam) return;
    const id = Number(focusParam);
    if (Number.isFinite(id) && id > 0) {
      setMapModeFilter('All');
      setSelectedId(id);
      setFollowId(id);
      setFocusTransportSignal({ id, ts: Date.now() });
      setSearchParams({}, { replace: true });
    }
  }, [searchParams, setSearchParams]);

  const selectedTransport = useMemo(
    () =>
      inspectedTransport && inspectedTransport.id === selectedId
        ? inspectedTransport
        : transports.find((t) => t.id === selectedId) || null,
    [inspectedTransport, transports, selectedId]
  );

  const mapFilteredIds = useMemo(() => {
    if (mapModeFilter === 'All') return null;
    if (mapModeFilter === 'Delayed') {
      return transports
        .filter((t) => t.status === 'Delayed' || t.status === 'Rerouting')
        .map((t) => t.id);
    }
    return transports.filter((t) => t.type === mapModeFilter).map((t) => t.id);
  }, [transports, mapModeFilter]);

  const delayedVehicles = useMemo(() => {
    const source = disruptedSample?.length
      ? disruptedSample
      : transports.filter((t) => t.status === 'Delayed' || t.status === 'Rerouting');
    return [...source].sort(
      (a, b) =>
        (b.latestPrediction?.delayRiskPercent ?? 0) -
        (a.latestPrediction?.delayRiskPercent ?? 0)
    );
  }, [disruptedSample, transports]);

  const filteredVehicles = useMemo(() => {
    if (searchResults.length > 0 || vehicleQuery.trim() !== '') {
      return searchResults;
    }
    return transports.slice(0, 50);
  }, [searchResults, vehicleQuery, transports]);

  const handlePlaceSearch = async (e) => {
    e.preventDefault();
    const q = placeQuery.trim();
    if (q.length < 2) {
      setPlaceResults([]);
      return;
    }

    setSearchingPlace(true);
    try {
      const url = `https://nominatim.openstreetmap.org/search?format=json&limit=5&q=${encodeURIComponent(q)}`;
      const resp = await fetch(url);
      if (resp.ok) {
        const data = await resp.json();
        const mapped = data.map((item) => ({
          name: item.display_name,
          lat: Number(item.lat),
          lng: Number(item.lon)
        }));
        if (mapped.length > 0) {
          setPlaceResults(mapped);
          return;
        }
      }
      const localMatches = FALLBACK_PLACES.filter((p) =>
        p.name.toLowerCase().includes(q.toLowerCase())
      );
      setPlaceResults(localMatches);
    } catch {
      const localMatches = FALLBACK_PLACES.filter((p) =>
        p.name.toLowerCase().includes(q.toLowerCase())
      );
      setPlaceResults(localMatches);
    } finally {
      setSearchingPlace(false);
    }
  };

  const selectPlaceResult = (place) => {
    setFollowId(null);
    setFlyToTarget({
      lng: place.lng,
      lat: place.lat,
      zoom: 11.8,
      pitch: 25,
      showPin: true,
      label: place.name.split(',')[0],
      ts: Date.now()
    });
    setPlaceResults([]);
  };

  const handleRegionJump = (region) => {
    setFollowId(null);
    setFlyToTarget({
      lng: region.lng,
      lat: region.lat,
      zoom: region.zoom,
      pitch: region.pitch,
      showPin: false,
      ts: Date.now()
    });
  };

  const handleSelectVehicleFromList = async (t) => {
    ingestVehicle(t);
    setMapModeFilter('All');
    setSelectedId(t.id);
    setShowAltRoute(false);
    setFollowId(null);
    setVehiclePanelOpen(false);
    setFlyToTarget({
      lng: t.lng,
      lat: t.lat,
      zoom: t.type === 'Truck' ? 11.5 : t.type === 'Ship' ? 8.2 : 7.2,
      pitch: 46,
      showPin: false,
      ts: Date.now()
    });
    setFocusTransportSignal({ id: t.id, ts: Date.now() });
    try {
      const full = await trackingService.getTransportById(t.id);
      if (full) {
        setInspectedTransport(full);
        ingestVehicle(full);
      }
    } catch {
      // ignore fallback
    }
  };

  const toggleKpiMode = (mode) => {
    setMapModeFilter((prev) => (prev === mode ? 'All' : mode));
  };

  const handleDropChaosZone = async ({ type, centerLat, centerLng }) => {
    await trackingService.addChaosZone({
      type,
      centerLat,
      centerLng,
      radiusKm: type === 'Storm' ? 280 : 120,
      severity: 0.8
    });
    setChaosPlacementMode(null);
  };

  const handleInjectAtTransport = async (transport) => {
    const type = transport.type === 'Truck' ? 'TrafficJam' : 'Storm';
    await trackingService.addChaosZone({
      type,
      centerLat: transport.lat,
      centerLng: transport.lng,
      radiusKm: type === 'Storm' ? 260 : 110,
      severity: 0.85
    });
  };

  const trucksCount = fleetStats?.truckCount || transports.filter((t) => t.type === 'Truck').length;
  const shipsCount = fleetStats?.shipCount || transports.filter((t) => t.type === 'Ship').length;
  const flightsCount = fleetStats?.flightCount || transports.filter((t) => t.type === 'Flight').length;
  const delayedCount =
    fleetStats?.delayedCount ??
    transports.filter((t) => t.status === 'Delayed' || t.status === 'Rerouting').length;

  return (
    <div className="relative w-full h-full flex overflow-hidden bg-[#0A0A0B]">
      <div className="relative flex-1 h-full min-w-0">
        <Global3DMap
          selectedTransportId={selectedId}
          onSelectTransport={(id) => {
            setSelectedId(id);
            setShowAltRoute(false);
            if (!id) setFollowId(null);
          }}
          followTransportId={followId}
          onBreakFollow={() => setFollowId(null)}
          activeRoute={selectedTransport?.activeRoute}
          alternativeRoute={selectedTransport?.alternativeRoute}
          showAlternativeRoute={showAltRoute}
          chaosPlacementMode={chaosPlacementMode}
          onDropChaosZone={handleDropChaosZone}
          flyToTarget={flyToTarget}
          focusTransportSignal={focusTransportSignal}
          filterTransportIds={mapFilteredIds}
          enableViewportStreaming={true}
        />

        {/* Top-Left Overlay: Search + Region Bookmarks + Clickable KPI Strip */}
        <div className="absolute top-3 left-3 right-16 pointer-events-none flex flex-col gap-2 z-10">
          {/* Search & Region Bookmarks Row */}
          <div className="flex flex-wrap items-center gap-2">
            {/* Place Search */}
            <div className="relative pointer-events-auto">
              <form
                onSubmit={handlePlaceSearch}
                className="flex items-center bg-[#141416] border border-[#27272A] rounded-lg overflow-hidden focus-within:border-[#FFB500]"
              >
                <MapPin className="w-3.5 h-3.5 text-[#FFB500] ml-2.5 shrink-0" />
                <input
                  type="text"
                  value={placeQuery}
                  onChange={(e) => setPlaceQuery(e.target.value)}
                  placeholder="Search place (city, port)..."
                  className="bg-transparent text-xs text-[#FAFAFA] placeholder-[#71717A] px-2 py-1.5 w-44 sm:w-48 focus:outline-none"
                />
                {(placeQuery || flyToTarget?.showPin) && (
                  <button
                    type="button"
                    onClick={() => {
                      setPlaceQuery('');
                      setPlaceResults([]);
                      setFlyToTarget(null);
                    }}
                    className="p-1 text-[#71717A] hover:text-[#FAFAFA]"
                    title="Clear place"
                  >
                    <X className="w-3.5 h-3.5" />
                  </button>
                )}
                <button
                  type="submit"
                  disabled={searchingPlace}
                  className="px-2.5 py-1.5 bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold hover:bg-[#E5A200]"
                >
                  {searchingPlace ? '...' : 'Go'}
                </button>
              </form>

              {placeResults.length > 0 && (
                <div className="absolute left-0 mt-1.5 w-72 bg-[#141416] border border-[#27272A] rounded-lg shadow-xl overflow-hidden z-30">
                  {placeResults.map((p, idx) => (
                    <button
                      key={idx}
                      type="button"
                      onClick={() => selectPlaceResult(p)}
                      className="w-full text-left px-3 py-2 text-xs text-[#E4E4E7] hover:bg-[#1C1C20] border-b border-[#27272A] last:border-b-0 flex items-start gap-2"
                    >
                      <MapPin className="w-3.5 h-3.5 text-[#FFB500] shrink-0 mt-0.5" />
                      <span className="line-clamp-2">{p.name}</span>
                    </button>
                  ))}
                </div>
              )}
            </div>

            {/* Vehicle Search & Filter List */}
            <div className="relative pointer-events-auto">
              <button
                type="button"
                onClick={() => setVehiclePanelOpen((v) => !v)}
                className={`flex items-center gap-2 px-3 py-1.5 rounded-lg text-xs font-medium border transition-colors ${
                  vehiclePanelOpen
                    ? 'bg-[#FFB500] text-[#0A0A0B] border-[#FFB500] font-semibold'
                    : 'bg-[#141416] text-[#FAFAFA] border-[#27272A] hover:border-[#FFB500]'
                }`}
              >
                <Search className="w-3.5 h-3.5" />
                <span>Find Vehicle ({transports.length})</span>
                <ChevronDown className="w-3.5 h-3.5" />
              </button>

              {vehiclePanelOpen && (
                <div className="absolute left-0 mt-1.5 w-80 sm:w-96 bg-[#141416] border border-[#27272A] rounded-[12px] shadow-2xl overflow-hidden z-30">
                  <div className="p-2.5 border-b border-[#27272A] space-y-2">
                    <div className="relative">
                      <Search className="w-3.5 h-3.5 text-[#71717A] absolute left-2.5 top-1/2 -translate-y-1/2" />
                      <input
                        type="text"
                        autoFocus
                        value={vehicleQuery}
                        onChange={(e) => setVehicleQuery(e.target.value)}
                        placeholder="Filter by callsign, reg, driver, tracking..."
                        className="w-full pl-8 pr-7 py-1.5 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
                      />
                      {vehicleQuery && (
                        <button
                          type="button"
                          onClick={() => setVehicleQuery('')}
                          className="absolute right-2 top-1/2 -translate-y-1/2 text-[#71717A] hover:text-[#FAFAFA]"
                        >
                          <X className="w-3.5 h-3.5" />
                        </button>
                      )}
                    </div>

                    <div className="flex items-center gap-1 flex-wrap">
                      {['All', ...Object.keys(TRANSPORT_MODES)].map((mode) => (
                        <button
                          key={mode}
                          type="button"
                          onClick={() => setVehicleModeFilter(mode)}
                          className={`px-2 py-1 rounded text-[11px] font-medium border ${
                            vehicleModeFilter === mode
                              ? 'bg-[#FFB500] text-[#0A0A0B] border-[#FFB500] font-semibold'
                              : 'bg-[#0A0A0B] text-[#A1A1AA] border-[#27272A] hover:text-[#FAFAFA]'
                          }`}
                        >
                          {mode}
                        </button>
                      ))}
                    </div>
                  </div>

                  <div className="max-h-72 overflow-y-auto divide-y divide-[#27272A]">
                    {filteredVehicles.length === 0 ? (
                      <p className="p-4 text-xs text-[#71717A] text-center">
                        No vehicles match "{vehicleQuery}".
                      </p>
                    ) : (
                      filteredVehicles.map((t) => {
                        const Icon =
                          t.type === 'Flight' ? Plane : t.type === 'Ship' ? Ship : Truck;
                        const isSel = t.id === selectedId;
                        return (
                          <button
                            key={t.id}
                            type="button"
                            onClick={() => handleSelectVehicleFromList(t)}
                            className={`w-full text-left px-3 py-2.5 flex items-center justify-between gap-2 transition-colors ${
                              isSel ? 'bg-[#2A1B05]' : 'hover:bg-[#1C1C20]'
                            }`}
                          >
                            <div className="flex items-center gap-2.5 min-w-0">
                              <div className="w-7 h-7 rounded-md bg-[#0A0A0B] border border-[#27272A] flex items-center justify-center text-[#FFB500] shrink-0">
                                <Icon className="w-3.5 h-3.5" />
                              </div>
                              <div className="min-w-0">
                                <p className="text-xs font-semibold text-[#FAFAFA] truncate">
                                  {t.callsign}{' '}
                                  <span className="text-[11px] font-normal text-[#A1A1AA]">
                                    · {t.registrationId}
                                  </span>
                                </p>
                                <p className="text-[11px] text-[#71717A] truncate">
                                  {t.operator?.fullName || t.type}
                                  {t.activeTrackingId ? ` · ${t.activeTrackingId}` : ''}
                                </p>
                              </div>
                            </div>
                            <StatusBadge status={t.status} />
                          </button>
                        );
                      })
                    )}
                  </div>
                </div>
              )}
            </div>

            {/* Region Camera Presets */}
            <div className="hidden xl:flex items-center gap-1 pointer-events-auto bg-[#141416] border border-[#27272A] rounded-lg p-1">
              <Globe className="w-3.5 h-3.5 text-[#FFB500] ml-1.5 mr-0.5" />
              {REGION_BOOKMARKS.map((reg) => (
                <button
                  key={reg.label}
                  type="button"
                  onClick={() => handleRegionJump(reg)}
                  className="px-2 py-0.5 rounded text-[11px] font-medium text-[#A1A1AA] hover:text-[#FAFAFA] hover:bg-[#1C1C20]"
                >
                  {reg.label}
                </button>
              ))}
            </div>
          </div>

          {/* Clickable Mode Filter KPI Strip */}
          <div className="flex flex-wrap gap-2">
            <button
              type="button"
              onClick={() => toggleKpiMode('Truck')}
              className={`pointer-events-auto rounded-lg px-3 py-1.5 flex items-center gap-2 border transition-colors ${
                mapModeFilter === 'Truck'
                  ? 'bg-[#2A1B05] border-[#FFB500]'
                  : 'bg-[#141416] border-[#27272A] hover:border-[#FFB500]'
              }`}
              title="Filter map to Trucks"
            >
              <Truck className="w-3.5 h-3.5 text-[#FFB500]" />
              <span className="text-xs text-[#A1A1AA]">Trucks</span>
              <span className="text-xs font-semibold text-[#FAFAFA] tabular-nums">
                {trucksCount.toLocaleString()}
              </span>
            </button>

            <button
              type="button"
              onClick={() => toggleKpiMode('Ship')}
              className={`pointer-events-auto rounded-lg px-3 py-1.5 flex items-center gap-2 border transition-colors ${
                mapModeFilter === 'Ship'
                  ? 'bg-[#042F2E] border-[#2DD4BF]'
                  : 'bg-[#141416] border-[#27272A] hover:border-[#2DD4BF]'
              }`}
              title="Filter map to Ships"
            >
              <Ship className="w-3.5 h-3.5 text-[#2DD4BF]" />
              <span className="text-xs text-[#A1A1AA]">Ships</span>
              <span className="text-xs font-semibold text-[#FAFAFA] tabular-nums">
                {shipsCount.toLocaleString()}
              </span>
            </button>

            <button
              type="button"
              onClick={() => toggleKpiMode('Flight')}
              className={`pointer-events-auto rounded-lg px-3 py-1.5 flex items-center gap-2 border transition-colors ${
                mapModeFilter === 'Flight'
                  ? 'bg-[#1E1B4B] border-[#A78BFA]'
                  : 'bg-[#141416] border-[#27272A] hover:border-[#A78BFA]'
              }`}
              title="Filter map to Flights"
            >
              <Plane className="w-3.5 h-3.5 text-[#A78BFA]" />
              <span className="text-xs text-[#A1A1AA]">Flights</span>
              <span className="text-xs font-semibold text-[#FAFAFA] tabular-nums">
                {flightsCount.toLocaleString()}
              </span>
            </button>

            <div className="pointer-events-auto bg-[#141416] border border-[#27272A] rounded-lg px-3 py-1.5 flex items-center gap-2">
              <Package className="w-3.5 h-3.5 text-[#38BDF8]" />
              <span className="text-xs text-[#A1A1AA]">In Transit</span>
              <span className="text-xs font-semibold text-[#FAFAFA] tabular-nums">
                {kpis?.inTransitShipments ?? '—'}
              </span>
            </div>

            <div className="pointer-events-auto bg-[#141416] border border-[#27272A] rounded-lg px-3 py-1.5 flex items-center gap-2">
              <Activity className="w-3.5 h-3.5 text-[#4ADE80]" />
              <span className="text-xs text-[#A1A1AA]">Avg ML Risk</span>
              <span className="text-xs font-semibold text-[#FAFAFA] tabular-nums">
                {kpis ? `${kpis.averageDelayRiskPercent}%` : '—'}
              </span>
            </div>

            <button
              type="button"
              onClick={() => toggleKpiMode('Delayed')}
              className={`pointer-events-auto rounded-lg px-3 py-1.5 flex items-center gap-2 border transition-colors ${
                mapModeFilter === 'Delayed'
                  ? 'bg-[#3B0A0A] border-[#EF4444]'
                  : 'bg-[#141416] border-[#27272A] hover:border-[#EF4444]'
              }`}
              title="Filter map to Delayed vehicles"
            >
              <AlertTriangle
                className={`w-3.5 h-3.5 ${delayedCount + chaosZones.length > 0 ? 'text-[#F87171]' : 'text-[#71717A]'}`}
              />
              <span className="text-xs text-[#A1A1AA]">Delayed</span>
              <span className="text-xs font-semibold text-[#FAFAFA] tabular-nums">{delayedCount}</span>
            </button>

            <div className="relative pointer-events-auto">
              <button
                type="button"
                onClick={() => setTriageOpen((v) => !v)}
                className={`rounded-lg px-3 py-1.5 flex items-center gap-1.5 border text-xs font-medium transition-colors ${
                  triageOpen || delayedVehicles.length > 0
                    ? 'bg-[#141416] border-[#7F1D1D] text-[#FCA5A5] hover:border-[#EF4444]'
                    : 'bg-[#141416] border-[#27272A] text-[#A1A1AA] hover:border-[#FFB500]'
                }`}
              >
                <Activity className="w-3.5 h-3.5 text-[#F87171]" />
                <span>Triage ({delayedVehicles.length})</span>
                <ChevronDown className="w-3 h-3" />
              </button>

              {triageOpen && (
                <div className="absolute left-0 mt-1.5 w-80 bg-[#141416] border border-[#27272A] rounded-[12px] shadow-2xl overflow-hidden z-30">
                  <div className="px-3 py-2 border-b border-[#27272A] flex items-center justify-between text-xs">
                    <span className="font-semibold text-[#FAFAFA]">Active Fleet Disruptions</span>
                    <span className="text-[11px] text-[#71717A] tabular-nums">
                      {delayedVehicles.length} unit(s)
                    </span>
                  </div>
                  <div className="max-h-64 overflow-y-auto divide-y divide-[#27272A]">
                    {delayedVehicles.length === 0 ? (
                      <p className="p-3 text-xs text-[#71717A]">
                        All corridors clear — zero active disruptions across {transports.length} units.
                      </p>
                    ) : (
                      delayedVehicles.slice(0, 25).map((v) => (
                        <button
                          key={v.id}
                          type="button"
                          onClick={() => {
                            handleSelectVehicleFromList(v);
                            setTriageOpen(false);
                          }}
                          className="w-full text-left px-3 py-2 hover:bg-[#1C1C20] flex items-center justify-between gap-2 text-xs"
                        >
                          <div className="min-w-0">
                            <p className="font-semibold text-[#FAFAFA] truncate flex items-center gap-1.5">
                              <span>{v.callsign}</span>
                              <span className="text-[#A1A1AA] font-normal">· {v.type}</span>
                              {v.activeHazardType && (
                                <span className="px-1.5 py-0.5 rounded bg-[#3B0A0A] border border-[#7F1D1D] text-[10px] text-[#FCA5A5]">
                                  {v.activeHazardType}
                                </span>
                              )}
                            </p>
                            <p className="text-[11px] text-[#71717A] truncate">
                              {v.originName} → {v.destinationName}
                              {v.activeTrackingId ? ` · ${v.activeTrackingId}` : ''}
                            </p>
                            {v.activeHazardReason && (
                              <p className="text-[10px] text-[#FCA5A5] truncate mt-0.5">
                                {v.activeHazardReason}
                              </p>
                            )}
                          </div>
                          <span className="text-[11px] font-semibold text-[#F87171] tabular-nums shrink-0">
                            {v.latestPrediction?.delayRiskPercent ?? 0}% risk
                          </span>
                        </button>
                      ))
                    )}
                  </div>
                </div>
              )}
            </div>

            {mapModeFilter !== 'All' && (
              <button
                type="button"
                onClick={() => setMapModeFilter('All')}
                className="pointer-events-auto bg-[#FFB500] text-[#0A0A0B] rounded-lg px-2.5 py-1.5 text-xs font-semibold"
              >
                Show All
              </button>
            )}
          </div>
        </div>

        {/* Bottom-Left Compact Map Legend */}
        <div className="absolute bottom-20 sm:bottom-4 left-3 z-10">
          {legendOpen && (
            <div className="mb-2 bg-[#141416] border border-[#27272A] rounded-[12px] p-3 text-[11px] space-y-1.5 w-52 shadow-xl">
              <p className="font-semibold text-[#FAFAFA] pb-1 border-b border-[#27272A]">Map Legend</p>
              <div className="flex items-center gap-2 text-[#D4D4D8]">
                <span className="w-3 h-0.5 bg-[#F97316] inline-block" /> Map Roads (Orange)
              </div>
              <div className="flex items-center gap-2 text-[#D4D4D8]">
                <span className="w-3 h-0.5 bg-[#38BDF8] inline-block" /> Truck Route (Sky Blue)
              </div>
              <div className="flex items-center gap-2 text-[#D4D4D8]">
                <span className="w-3 h-0.5 bg-[#2DD4BF] inline-block" /> Ship Lane (Teal)
              </div>
              <div className="flex items-center gap-2 text-[#D4D4D8]">
                <span className="w-3 h-0.5 bg-[#A78BFA] inline-block" /> Flight / Alt Path (Violet)
              </div>
              <div className="flex items-center gap-2 text-[#D4D4D8]">
                <span className="w-3 h-0.5 bg-[#F59E0B] inline-block" /> Freight Rail (Amber)
              </div>
              <div className="flex items-center gap-2 text-[#D4D4D8]">
                <span className="w-3 h-0.5 bg-[#EC4899] inline-block" /> Cargo Drone (Magenta)
              </div>
              <div className="flex items-center gap-2 text-[#D4D4D8]">
                <span className="w-2.5 h-2.5 rounded-full bg-[#EF4444]/60 border border-[#EF4444] inline-block" /> Storm / Bottleneck
              </div>
            </div>
          )}
          <button
            type="button"
            onClick={() => setLegendOpen((v) => !v)}
            className="bg-[#141416] border border-[#27272A] hover:border-[#FFB500] text-[#FAFAFA] rounded-lg px-2.5 py-1.5 text-xs font-medium inline-flex items-center gap-1.5"
          >
            <Layers className="w-3.5 h-3.5 text-[#FFB500]" />
            Legend
          </button>
        </div>

        {/* Floating Simulation & Chaos Control Bar (lifts above Legend/Zoom badge when Inspector Drawer narrows map) */}
        <div
          className={`absolute left-3 right-3 flex justify-center pointer-events-none z-10 ${
            selectedTransport ? 'bottom-16' : 'bottom-16 xl:bottom-4'
          }`}
        >
          <div className="pointer-events-auto">
            <ChaosControls
              chaosPlacementMode={chaosPlacementMode}
              onSetChaosPlacementMode={setChaosPlacementMode}
            />
          </div>
        </div>
      </div>

      {/* Collapsible Transport Inspector Drawer */}
      <TransportInspectorDrawer
        transport={selectedTransport}
        isOpen={Boolean(selectedTransport)}
        onClose={() => {
          setSelectedId(null);
          setFollowId(null);
        }}
        isLocked={followId === selectedId && selectedId !== null}
        onToggleLock={() =>
          setFollowId((prev) => (prev === selectedId ? null : selectedId))
        }
        showAltRoute={showAltRoute}
        onToggleAltRoute={() => setShowAltRoute((v) => !v)}
        isAdmin={true}
        onInjectIncident={handleInjectAtTransport}
      />
    </div>
  );
}
