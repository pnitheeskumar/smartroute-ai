import { useEffect, useRef, useState } from 'react';
import * as maplibregl from 'maplibre-gl';
import maplibreWorkerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?url';
import { useSignalR } from '../../context/SignalRContext';
import {
  MODE_ROUTE_COLOR_MATCH_EXPRESSION,
  resolveTransportMode
} from '../../constants/transportModes';

maplibregl.setWorkerUrl(maplibreWorkerUrl);

const OPENFREEMAP_DARK = 'https://tiles.openfreemap.org/styles/dark';

const REGISTERED_MODE_KEYS = ['Truck', 'Ship', 'Flight', 'Rail', 'CargoDrone', 'Custom'];

function draw2DVehicleCanvas(type, delayed) {
  const size = 64;
  const canvas = document.createElement('canvas');
  canvas.width = size;
  canvas.height = size;
  const ctx = canvas.getContext('2d');
  if (!ctx) return null;

  ctx.clearRect(0, 0, size, size);
  ctx.save();
  ctx.translate(size / 2, size / 2);
  ctx.lineJoin = 'round';
  ctx.lineCap = 'round';

  const alertFill = '#EF4444';
  const alertDark = '#991B1B';
  const outline = '#090D16';

  if (type === 'Flight') {
    // Sleek Top-Down Swept Wing Jet
    ctx.fillStyle = delayed ? alertFill : '#38BDF8';
    ctx.strokeStyle = outline;
    ctx.lineWidth = 2.4;
    ctx.beginPath();
    ctx.moveTo(0, -10);
    ctx.lineTo(25, 4);
    ctx.lineTo(25, 9);
    ctx.lineTo(4, 2);
    ctx.lineTo(4, 15);
    ctx.lineTo(12, 22);
    ctx.lineTo(12, 25);
    ctx.lineTo(0, 21);
    ctx.lineTo(-12, 25);
    ctx.lineTo(-12, 22);
    ctx.lineTo(-4, 15);
    ctx.lineTo(-4, 2);
    ctx.lineTo(-25, 9);
    ctx.lineTo(-25, 4);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();

    // Fuselage
    ctx.fillStyle = delayed ? '#FEE2E2' : '#FAFAFA';
    ctx.beginPath();
    ctx.moveTo(0, -26);
    ctx.lineTo(3.8, -14);
    ctx.lineTo(3.8, 22);
    ctx.lineTo(0, 25);
    ctx.lineTo(-3.8, 22);
    ctx.lineTo(-3.8, -14);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();

    // Tail Accent
    ctx.fillStyle = delayed ? alertDark : '#A78BFA';
    ctx.fillRect(-1.8, 12, 3.6, 11);
  } else if (type === 'Ship') {
    // Tapered Top-Down Cargo Vessel
    ctx.fillStyle = delayed ? alertFill : '#2DD4BF';
    ctx.strokeStyle = outline;
    ctx.lineWidth = 2.6;
    ctx.beginPath();
    ctx.moveTo(0, -27);
    ctx.lineTo(10, -10);
    ctx.lineTo(9.5, 24);
    ctx.lineTo(-9.5, 24);
    ctx.lineTo(-10, -10);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();

    // Container Deck
    ctx.fillStyle = delayed ? alertDark : '#FFB500';
    ctx.fillRect(-6, -12, 12, 22);
    // Bridge
    ctx.fillStyle = '#FAFAFA';
    ctx.fillRect(-6.5, 13, 13, 7);
  } else if (type === 'Rail') {
    // Locomotive + Intermodal Cars
    ctx.strokeStyle = outline;
    ctx.lineWidth = 2.2;
    ctx.fillStyle = delayed ? alertFill : '#F59E0B';
    ctx.fillRect(-6.5, -25, 13, 16);
    ctx.strokeRect(-6.5, -25, 13, 16);
    ctx.fillStyle = delayed ? alertDark : '#FFB500';
    ctx.fillRect(-6, -6, 12, 14);
    ctx.strokeRect(-6, -6, 12, 14);
    ctx.fillStyle = delayed ? alertFill : '#38BDF8';
    ctx.fillRect(-6, 11, 12, 14);
    ctx.strokeRect(-6, 11, 12, 14);
  } else if (type === 'CargoDrone') {
    // Quadcopter Freight Pod
    ctx.strokeStyle = '#FAFAFA';
    ctx.lineWidth = 3;
    ctx.beginPath();
    ctx.moveTo(-16, -16);
    ctx.lineTo(16, 16);
    ctx.moveTo(16, -16);
    ctx.lineTo(-16, 16);
    ctx.stroke();

    for (const [rx, ry] of [
      [-16, -16],
      [16, -16],
      [-16, 16],
      [16, 16]
    ]) {
      ctx.beginPath();
      ctx.arc(rx, ry, 5.5, 0, Math.PI * 2);
      ctx.strokeStyle = delayed ? alertFill : '#EC4899';
      ctx.lineWidth = 2.2;
      ctx.stroke();
    }
    ctx.fillStyle = delayed ? alertFill : '#EC4899';
    ctx.fillRect(-7, -9, 14, 18);
  } else if (type === 'Truck') {
    // Top-Down Semi-Truck (Cab + Amber Trailer + Cyan Windshield)
    ctx.strokeStyle = outline;
    ctx.lineWidth = 2.5;
    ctx.fillStyle = delayed ? alertFill : '#FFB500';
    ctx.fillRect(-8, -6, 16, 29);
    ctx.strokeRect(-8, -6, 16, 29);

    ctx.fillStyle = delayed ? alertDark : '#3B2314';
    ctx.fillRect(-7.5, -22, 15, 13);
    ctx.strokeRect(-7.5, -22, 15, 13);

    ctx.fillStyle = '#38BDF8';
    ctx.fillRect(-5.5, -20, 11, 4.5);
  } else {
    const modeDef = resolveTransportMode(type);
    ctx.fillStyle = delayed ? alertFill : modeDef.accentColor;
    ctx.strokeStyle = outline;
    ctx.lineWidth = 2.5;
    ctx.beginPath();
    ctx.moveTo(0, -23);
    ctx.lineTo(11, 14);
    ctx.lineTo(0, 22);
    ctx.lineTo(-11, 14);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
  }

  ctx.restore();
  return ctx.getImageData(0, 0, size, size);
}

function register2DVehicleIcons(map) {
  for (const key of REGISTERED_MODE_KEYS) {
    for (const delayed of [false, true]) {
      const iconId = `${key}-${delayed ? 'delayed' : 'normal'}`;
      if (map.hasImage(iconId)) continue;
      const img = draw2DVehicleCanvas(key, delayed);
      if (img) {
        map.addImage(iconId, img);
      }
    }
  }
}

function resolve2DIconKey(type, delayed) {
  const key = REGISTERED_MODE_KEYS.includes(type) ? type : 'Custom';
  return `${key}-${delayed ? 'delayed' : 'normal'}`;
}

function createCirclePolygon(lng, lat, radiusKm, steps = 48) {
  const coords = [];
  const earthRadius = 6371;
  const latRad = (lat * Math.PI) / 180;
  const lngRad = (lng * Math.PI) / 180;
  const d = radiusKm / earthRadius;

  for (let i = 0; i <= steps; i++) {
    const bearing = (i * 2 * Math.PI) / steps;
    const pLat = Math.asin(
      Math.sin(latRad) * Math.cos(d) + Math.cos(latRad) * Math.sin(d) * Math.cos(bearing)
    );
    const pLng =
      lngRad +
      Math.atan2(
        Math.sin(bearing) * Math.sin(d) * Math.cos(latRad),
        Math.cos(d) - Math.sin(latRad) * Math.sin(pLat)
      );
    coords.push([
      Number(((pLng * 180) / Math.PI).toFixed(5)),
      Number(((pLat * 180) / Math.PI).toFixed(5))
    ]);
  }
  return [coords];
}

function shortestAngleLerp(a, b, t) {
  const diff = ((((b - a) % 360) + 540) % 360) - 180;
  return (a + diff * t + 360) % 360;
}

function rotateAndTranslatePart(lng, lat, headingDeg, localRing, scale) {
  const rad = (headingDeg * Math.PI) / 180;
  const cosR = Math.cos(rad);
  const sinR = Math.sin(rad);
  const cosLat = Math.max(0.2, Math.cos((lat * Math.PI) / 180));
  const metersPerDegLat = 111320;
  const metersPerDegLng = 111320 * cosLat;

  return localRing.map(([lx, ly]) => {
    const sx = lx * scale;
    const sy = ly * scale;
    const eastM = sx * cosR + sy * sinR;
    const northM = -sx * sinR + sy * cosR;
    return [
      Number((lng + eastM / metersPerDegLng).toFixed(6)),
      Number((lat + northM / metersPerDegLat).toFixed(6))
    ];
  });
}

function buildVehicle3DFeatures(id, lng, lat, heading, type, delayed, zoom, useCompact = false) {
  const cosLat = Math.max(0.25, Math.cos((lat * Math.PI) / 180));
  const metersPerPx = (78271.517 * cosLat) / Math.pow(2, zoom);
  // Crisp proportional 3D scale across world zoom -> city close-up
  const pixelFactor =
    zoom < 4.5
      ? 0.86 + Math.max(0, zoom - 1.45) * 0.14
      : 1.28 + Math.min(1.75, (zoom - 4.5) * 0.14);
  const rawScale = Math.max(0.85, metersPerPx * pixelFactor);
  const scale = zoom < 6.5 ? Math.min(rawScale, 900) : rawScale;
  const heightRatio = zoom < 6.5 ? 0.45 : 0.92;
  const maxHeightScale = zoom < 6.5 ? 180 : zoom < 10 ? 600 : 1800;
  const heightScale = Math.min(scale * heightRatio, maxHeightScale);
  const features = [];

  const pushPart = (ring, color, baseM, heightM) => {
    features.push({
      type: 'Feature',
      properties: {
        transportId: id,
        color,
        base: Math.round(baseM * heightScale),
        height: Math.round(heightM * heightScale)
      },
      geometry: {
        type: 'Polygon',
        coordinates: [rotateAndTranslatePart(lng, lat, heading, ring, scale)]
      }
    });
  };

  // At global overview, render sculpted 1-part 3D silhouettes so all 360 models stay sharp at 60 FPS
  if (useCompact) {
    if (type === 'Flight') {
      pushPart(
        [
          [0, 9.6],
          [1.6, 2.2],
          [9.4, -2.6],
          [9.4, -4.4],
          [1.6, -1.1],
          [1.2, -7.8],
          [3.2, -9.2],
          [-3.2, -9.2],
          [-1.2, -7.8],
          [-1.6, -1.1],
          [-9.4, -4.4],
          [-9.4, -2.6],
          [-1.6, 2.2],
          [0, 9.6]
        ],
        delayed ? '#EF4444' : '#A78BFA',
        9.0,
        12.4
      );
    } else if (type === 'Ship') {
      pushPart(
        [
          [0, 11.4],
          [3.1, 4.8],
          [2.8, -10.4],
          [-2.8, -10.4],
          [-3.1, 4.8],
          [0, 11.4]
        ],
        delayed ? '#EF4444' : '#2DD4BF',
        0,
        4.2
      );
    } else if (type === 'Rail') {
      pushPart(
        [
          [-1.6, -9.8],
          [1.6, -9.8],
          [1.6, 8.2],
          [0, 9.8],
          [-1.6, 8.2],
          [-1.6, -9.8]
        ],
        delayed ? '#EF4444' : '#F59E0B',
        0.2,
        3.6
      );
    } else if (type === 'CargoDrone') {
      pushPart(
        [
          [0, 6.2],
          [5.5, 0],
          [0, -6.2],
          [-5.5, 0],
          [0, 6.2]
        ],
        delayed ? '#EF4444' : '#EC4899',
        4.2,
        6.6
      );
    } else {
      const modeDef = resolveTransportMode(type);
      pushPart(
        [
          [-1.9, -6.8],
          [1.9, -6.8],
          [1.9, 4.4],
          [1.2, 6.2],
          [-1.2, 6.2],
          [-1.9, 4.4],
          [-1.9, -6.8]
        ],
        delayed ? '#EF4444' : modeDef.accentColor,
        0.4,
        4.2
      );
    }
    return features;
  }

  if (type === 'Flight') {
    const airBase = 12;
    pushPart(
      [
        [-1.05, -9.0],
        [1.05, -9.0],
        [1.15, -3.5],
        [1.15, 5.0],
        [0.65, 8.0],
        [0, 10.0],
        [-0.65, 8.0],
        [-1.15, 5.0],
        [-1.15, -3.5],
        [-1.05, -9.0]
      ],
      delayed ? '#FEE2E2' : '#FAFAFA',
      airBase + 0.2,
      airBase + 2.4
    );
    pushPart(
      [
        [-0.68, 6.4],
        [0.68, 6.4],
        [0.48, 8.0],
        [-0.48, 8.0],
        [-0.68, 6.4]
      ],
      '#0F172A',
      airBase + 1.5,
      airBase + 2.5
    );
    pushPart(
      [
        [-9.4, -2.8],
        [-0.9, 2.6],
        [0.9, 2.6],
        [9.4, -2.8],
        [9.4, -4.3],
        [0.9, -0.2],
        [-0.9, -0.2],
        [-9.4, -4.3],
        [-9.4, -2.8]
      ],
      delayed ? '#DC2626' : '#38BDF8',
      airBase + 0.7,
      airBase + 1.4
    );
    pushPart(
      [
        [-0.35, -8.8],
        [0.35, -8.8],
        [0.35, -5.8],
        [-0.35, -5.8],
        [-0.35, -8.8]
      ],
      delayed ? '#B91C1C' : '#A78BFA',
      airBase + 2.3,
      airBase + 5.5
    );
  } else if (type === 'Ship') {
    pushPart(
      [
        [-2.8, -11.0],
        [2.8, -11.0],
        [3.1, 5.2],
        [0, 11.6],
        [-3.1, 5.2],
        [-2.8, -11.0]
      ],
      delayed ? '#DC2626' : '#0D9488',
      0,
      2.6
    );
    pushPart(
      [
        [-2.0, -5.5],
        [2.0, -5.5],
        [2.0, 4.6],
        [-2.0, 4.6],
        [-2.0, -5.5]
      ],
      delayed ? '#B91C1C' : '#FFB500',
      2.6,
      4.8
    );
    pushPart(
      [
        [-2.2, -9.6],
        [2.2, -9.6],
        [2.2, -7.0],
        [-2.2, -7.0],
        [-2.2, -9.6]
      ],
      '#FAFAFA',
      2.6,
      7.2
    );
  } else if (type === 'Truck') {
    // Clean 3D Semi-Truck (UPS Gold Cargo Box + Espresso Cab + Sky-Blue Windshield)
    pushPart(
      [
        [-1.75, -6.8],
        [1.75, -6.8],
        [1.75, 5.6],
        [-1.75, 5.6],
        [-1.75, -6.8]
      ],
      '#09090B',
      0,
      0.85
    );
    pushPart(
      [
        [-1.6, -6.6],
        [1.6, -6.6],
        [1.6, 1.9],
        [-1.6, 1.9],
        [-1.6, -6.6]
      ],
      delayed ? '#EF4444' : '#FFB500',
      0.85,
      3.95
    );
    pushPart(
      [
        [-1.5, 2.15],
        [1.5, 2.15],
        [1.4, 5.5],
        [-1.4, 5.5],
        [-1.5, 2.15]
      ],
      delayed ? '#B91C1C' : '#3B2314',
      0.85,
      3.35
    );
    pushPart(
      [
        [-1.25, 4.2],
        [1.25, 4.2],
        [1.25, 5.25],
        [-1.25, 5.25],
        [-1.25, 4.2]
      ],
      '#38BDF8',
      2.1,
      3.15
    );
  } else if (type === 'Rail') {
    // Intermodal Freight Rail (Locomotive + Double Container Cars)
    pushPart(
      [
        [-1.6, 2.2],
        [1.6, 2.2],
        [1.45, 7.6],
        [-1.45, 7.6],
        [-1.6, 2.2]
      ],
      delayed ? '#DC2626' : '#F59E0B',
      0.2,
      3.6
    );
    pushPart(
      [
        [-1.5, -4.2],
        [1.5, -4.2],
        [1.5, 1.8],
        [-1.5, 1.8],
        [-1.5, -4.2]
      ],
      '#FFB500',
      0.3,
      3.2
    );
    pushPart(
      [
        [-1.5, -10.4],
        [1.5, -10.4],
        [1.5, -4.6],
        [-1.5, -4.6],
        [-1.5, -10.4]
      ],
      '#38BDF8',
      0.3,
      3.2
    );
  } else if (type === 'CargoDrone') {
    // Autonomous Aerial Cargo Pod
    pushPart(
      [
        [-2.2, -3.5],
        [2.2, -3.5],
        [2.2, 3.5],
        [-2.2, 3.5],
        [-2.2, -3.5]
      ],
      delayed ? '#EF4444' : '#EC4899',
      4.5,
      6.8
    );
    pushPart(
      [
        [-5.2, -0.7],
        [5.2, -0.7],
        [5.2, 0.7],
        [-5.2, 0.7],
        [-5.2, -0.7]
      ],
      '#FAFAFA',
      5.4,
      6.1
    );
  } else {
    // Universal Extensible Carrier Pod for custom future modes
    const modeDef = resolveTransportMode(type);
    pushPart(
      [
        [-2.1, -6.2],
        [2.1, -6.2],
        [2.1, 6.2],
        [-2.1, 6.2],
        [-2.1, -6.2]
      ],
      delayed ? '#EF4444' : modeDef.accentColor,
      0.5,
      3.8
    );
  }

  return features;
}

function applyDarkOrangeRoadsPalette(map) {
  const setPaint = (layerId, prop, value) => {
    if (map.getLayer(layerId)) {
      try {
        map.setPaintProperty(layerId, prop, value);
      } catch {
        // Ignore if style variant omits layer property
      }
    }
  };

  // Rich dark continents, deep navy oceans, dark emerald parks
  setPaint('background', 'background-color', '#11151D');
  setPaint('water', 'fill-color', '#081224');
  setPaint('waterway', 'line-color', '#0D1E3A');
  setPaint('landcover_wood', 'fill-color', '#0F211B');
  setPaint('landuse_park', 'fill-color', '#122720');
  setPaint('landuse_residential', 'fill-color', '#161B24');
  setPaint('building', 'fill-color', '#1B212D');

  // All roads in cohesive Orange hierarchy
  setPaint('highway_motorway_inner', 'line-color', '#F97316');
  setPaint('highway_motorway_subtle', 'line-color', '#EA580C');
  setPaint('highway_motorway_casing', 'line-color', '#431407');
  setPaint('highway_major_inner', 'line-color', '#EA580C');
  setPaint('highway_major_subtle', 'line-color', '#C2410C');
  setPaint('highway_major_casing', 'line-color', '#431407');
  setPaint('highway_minor', 'line-color', '#9A3412');
  setPaint('highway_path', 'line-color', '#7C2D12');

  setPaint('boundary_country', 'line-color', '#334155');
  setPaint('boundary_state', 'line-color', '#273040');
}

export default function Global3DMap({
  selectedTransportId = null,
  onSelectTransport,
  followTransportId = null,
  onBreakFollow,
  activeRoute = null,
  alternativeRoute = null,
  showAlternativeRoute = false,
  chaosPlacementMode = null,
  onDropChaosZone,
  flyToTarget = null,
  focusTransportSignal = null,
  initialCenter = [10, 18],
  initialZoom = 1.45,
  followZoom = null,
  filterTransportIds = null,
  hideBackgroundRoutes = false,
  standaloneTelemetry = null,
  enableViewportStreaming = false
}) {
  const containerRef = useRef(null);
  const mapRef = useRef(null);
  const readyRef = useRef(false);
  const [mapReady, setMapReady] = useState(false);
  const hoveredIdRef = useRef(null);
  const isFlyingToTargetRef = useRef(false);
  const followCamStateRef = useRef({ lng: 0, lat: 0, bearing: 0, initialized: false });
  const standaloneBufferRef = useRef(new Map());
  const [mapHud, setMapHud] = useState({ zoom: initialZoom, active3d: 0, total: 0 });

  const propsRef = useRef({
    selectedTransportId,
    onSelectTransport,
    followTransportId,
    onBreakFollow,
    chaosPlacementMode,
    onDropChaosZone,
    filterTransportIds,
    enableViewportStreaming
  });
  propsRef.current = {
    selectedTransportId,
    onSelectTransport,
    followTransportId,
    onBreakFollow,
    chaosPlacementMode,
    onDropChaosZone,
    filterTransportIds,
    enableViewportStreaming
  };

  const {
    telemetryBufferRef: signalRBufferRef,
    chaosZones,
    transports: signalRTransports,
    clusters,
    fleetStats,
    updateViewport
  } = useSignalR();
  const activeBufferRef = standaloneTelemetry ? standaloneBufferRef : signalRBufferRef;
  const transports = standaloneTelemetry || signalRTransports;

  // Ingest standalone polling telemetry (used by guest /track/:trackingId view)
  useEffect(() => {
    if (!standaloneTelemetry) return;
    const now = performance.now();
    const buf = standaloneBufferRef.current;
    const activeIds = new Set();
    for (const item of standaloneTelemetry) {
      activeIds.add(item.id);
      const existing = buf.get(item.id);
      if (existing) {
        const elapsed = Math.min(1, (now - existing.updatedAt) / 2500);
        buf.set(item.id, {
          prevLat: existing.prevLat + (existing.nextLat - existing.prevLat) * elapsed,
          prevLng: existing.prevLng + (existing.nextLng - existing.prevLng) * elapsed,
          prevHeading: existing.nextHeading,
          nextLat: item.lat,
          nextLng: item.lng,
          nextHeading: item.heading,
          updatedAt: now,
          data: item
        });
      } else {
        buf.set(item.id, {
          prevLat: item.lat,
          prevLng: item.lng,
          prevHeading: item.heading,
          nextLat: item.lat,
          nextLng: item.lng,
          nextHeading: item.heading,
          updatedAt: now,
          data: item
        });
      }
    }
    for (const key of buf.keys()) {
      if (!activeIds.has(key)) buf.delete(key);
    }
  }, [standaloneTelemetry]);

  // Initialize Flat Mercator MapLibre v6 + Dark Orange-Road Theme + Zoom-Activated 3D Vehicles
  useEffect(() => {
    if (!containerRef.current || mapRef.current) return;

    const map = new maplibregl.Map({
      container: containerRef.current,
      style: OPENFREEMAP_DARK,
      center: initialCenter,
      zoom: initialZoom,
      pitch: 0,
      renderWorldCopies: false,
      canvasContextAttributes: { antialias: true }
    });

    map.addControl(new maplibregl.NavigationControl({ visualizePitch: true }), 'top-right');

    const handleUserDrag = (e) => {
      if (e.originalEvent && propsRef.current.followTransportId && propsRef.current.onBreakFollow) {
        propsRef.current.onBreakFollow();
      }
    };
    map.on('dragstart', handleUserDrag);

    map.on('style.load', () => {
      try {
        map.setProjection({ type: 'mercator' });
      } catch {
        // Default flat Mercator
      }

      applyDarkOrangeRoadsPalette(map);
      register2DVehicleIcons(map);

      // 3D Extruded City Buildings (zoom >= 15)
      const styleSources = map.getStyle()?.sources || {};
      const buildingSourceName = styleSources.openmaptiles ? 'openmaptiles' : Object.keys(styleSources)[0];
      if (buildingSourceName && !map.getLayer('smartroute-3d-buildings')) {
        try {
          map.addLayer({
            id: 'smartroute-3d-buildings',
            source: buildingSourceName,
            'source-layer': 'building',
            type: 'fill-extrusion',
            minzoom: 15,
            paint: {
              'fill-extrusion-color': '#1E2430',
              'fill-extrusion-height': ['coalesce', ['get', 'render_height'], 14],
              'fill-extrusion-base': ['coalesce', ['get', 'render_min_height'], 0],
              'fill-extrusion-opacity': 0.88
            }
          });
        } catch {
          // Ignore if source-layer building not present
        }
      }

      // Sources
      map.addSource('chaos-zones', {
        type: 'geojson',
        data: { type: 'FeatureCollection', features: [] }
      });

      map.addSource('all-routes', {
        type: 'geojson',
        data: { type: 'FeatureCollection', features: [] }
      });

      map.addSource('route-primary', {
        type: 'geojson',
        data: { type: 'FeatureCollection', features: [] }
      });

      map.addSource('route-alt', {
        type: 'geojson',
        data: { type: 'FeatureCollection', features: [] }
      });

      map.addSource('transports', {
        type: 'geojson',
        data: { type: 'FeatureCollection', features: [] }
      });

      map.addSource('transports-3d', {
        type: 'geojson',
        data: { type: 'FeatureCollection', features: [] }
      });

      map.addSource('searched-place', {
        type: 'geojson',
        data: { type: 'FeatureCollection', features: [] }
      });

      map.addSource('fleet-clusters', {
        type: 'geojson',
        data: { type: 'FeatureCollection', features: [] }
      });

      // Fleet Corridors — Data-driven mode colors
      map.addLayer({
        id: 'all-routes-line',
        type: 'line',
        source: 'all-routes',
        paint: {
          'line-color': MODE_ROUTE_COLOR_MATCH_EXPRESSION,
          'line-width': [
            'interpolate',
            ['linear'],
            ['zoom'],
            2,
            1.2,
            12,
            2.4
          ],
          'line-opacity': 0.38
        }
      });

      // Chaos Zone layer
      map.addLayer({
        id: 'chaos-zones-fill',
        type: 'fill',
        source: 'chaos-zones',
        paint: {
          'fill-color': ['match', ['get', 'type'], 'Storm', '#EF4444', '#FACC15'],
          'fill-opacity': 0.22
        }
      });

      map.addLayer({
        id: 'chaos-zones-outline',
        type: 'line',
        source: 'chaos-zones',
        paint: {
          'line-color': ['match', ['get', 'type'], 'Storm', '#EF4444', '#FACC15'],
          'line-width': 2.2,
          'line-dasharray': [2, 2]
        }
      });

      // Active & Alternative Vehicle Paths (Sky Blue & Violet, distinct from Orange roads)
      map.addLayer({
        id: 'route-alt-line',
        type: 'line',
        source: 'route-alt',
        paint: {
          'line-color': '#A78BFA',
          'line-width': 3.5,
          'line-dasharray': [3, 2],
          'line-opacity': 0.94
        }
      });

      map.addLayer({
        id: 'route-primary-line',
        type: 'line',
        source: 'route-primary',
        paint: {
          'line-color': '#38BDF8',
          'line-width': 4.2,
          'line-opacity': 0.96
        }
      });

      // GPU Feature-State Selection Halo Ring
      map.addLayer({
        id: 'transports-highlight',
        type: 'circle',
        source: 'transports',
        paint: {
          'circle-radius': [
            'case',
            ['boolean', ['feature-state', 'selected'], false],
            26,
            ['boolean', ['feature-state', 'hovered'], false],
            22,
            0
          ],
          'circle-color': 'rgba(56, 189, 248, 0.20)',
          'circle-stroke-width': [
            'case',
            ['boolean', ['feature-state', 'selected'], false],
            3,
            ['boolean', ['feature-state', 'hovered'], false],
            2,
            0
          ],
          'circle-stroke-color': '#38BDF8'
        }
      });

      // Crisp 2D Rotated Vector Sprites for ALL vehicles directly on the globe (no numbered cluster bubbles)
      map.addLayer({
        id: 'transports-2d-icons',
        type: 'symbol',
        source: 'transports',
        filter: ['!=', ['get', 'isHero'], true],
        layout: {
          'icon-image': ['get', 'iconKey'],
          'icon-rotate': ['get', 'heading'],
          'icon-rotation-alignment': 'map',
          'icon-size': ['interpolate', ['linear'], ['zoom'], 1.2, 0.28, 3.8, 0.44, 6.5, 0.56, 11, 0.72],
          'icon-allow-overlap': true,
          'icon-ignore-placement': true
        }
      });

      // Callsign Labels above vehicles (zoom >= 4.8)
      map.addLayer({
        id: 'transports-layer',
        type: 'symbol',
        source: 'transports',
        layout: {
          'text-field': ['step', ['zoom'], '', 4.8, ['get', 'callsign']],
          'text-font': ['Noto Sans Regular'],
          'text-size': 11,
          'text-offset': [0, 1.8],
          'text-anchor': 'top',
          'text-allow-overlap': false
        },
        paint: {
          'text-color': '#FAFAFA',
          'text-halo-color': '#090D16',
          'text-halo-width': 1.8
        }
      });

      // Full 3D Extruded Model (renders ONLY for clicked/selected or followed vehicle)
      map.addLayer({
        id: 'transports-3d-outline',
        type: 'line',
        source: 'transports-3d',
        paint: {
          'line-color': '#090D16',
          'line-width': ['interpolate', ['linear'], ['zoom'], 1.5, 0.7, 7, 1.2],
          'line-opacity': 0.75
        }
      });

      map.addLayer({
        id: 'transports-3d-layer',
        type: 'fill-extrusion',
        source: 'transports-3d',
        paint: {
          'fill-extrusion-color': ['get', 'color'],
          'fill-extrusion-height': ['get', 'height'],
          'fill-extrusion-base': ['get', 'base'],
          'fill-extrusion-opacity': 0.96
        }
      });

      // Searched Place Pin
      map.addLayer({
        id: 'searched-place-pin',
        type: 'circle',
        source: 'searched-place',
        paint: {
          'circle-radius': 8,
          'circle-color': '#FFB500',
          'circle-stroke-width': 2.5,
          'circle-stroke-color': '#090D16'
        }
      });

      map.addLayer({
        id: 'searched-place-label',
        type: 'symbol',
        source: 'searched-place',
        layout: {
          'text-field': ['get', 'label'],
          'text-font': ['Noto Sans Regular'],
          'text-size': 12,
          'text-offset': [0, 1.4],
          'text-anchor': 'top'
        },
        paint: {
          'text-color': '#FFB500',
          'text-halo-color': '#090D16',
          'text-halo-width': 2
        }
      });

      const interactiveLayers = [
        'transports-3d-layer',
        'transports-2d-icons',
        'transports-layer'
      ];

      map.on('mousemove', 'transports-2d-icons', (e) => {
        if (!e.features?.length) return;
        map.getCanvas().style.cursor = 'pointer';
        const id = e.features[0].id;
        if (hoveredIdRef.current !== null && hoveredIdRef.current !== id) {
          map.setFeatureState({ source: 'transports', id: hoveredIdRef.current }, { hovered: false });
        }
        hoveredIdRef.current = id;
        map.setFeatureState({ source: 'transports', id }, { hovered: true });
      });

      map.on('mousemove', 'transports-layer', (e) => {
        if (!e.features?.length) return;
        map.getCanvas().style.cursor = 'pointer';
        const id = e.features[0].id;
        if (hoveredIdRef.current !== null && hoveredIdRef.current !== id) {
          map.setFeatureState({ source: 'transports', id: hoveredIdRef.current }, { hovered: false });
        }
        hoveredIdRef.current = id;
        map.setFeatureState({ source: 'transports', id }, { hovered: true });
      });

      map.on('mousemove', 'transports-3d-layer', (e) => {
        if (!e.features?.length) return;
        map.getCanvas().style.cursor = 'pointer';
        const id = Number(e.features[0].properties.transportId);
        if (hoveredIdRef.current !== null && hoveredIdRef.current !== id) {
          map.setFeatureState({ source: 'transports', id: hoveredIdRef.current }, { hovered: false });
        }
        hoveredIdRef.current = id;
        map.setFeatureState({ source: 'transports', id }, { hovered: true });
      });

      const clearHover = () => {
        map.getCanvas().style.cursor = propsRef.current.chaosPlacementMode ? 'crosshair' : '';
        if (hoveredIdRef.current !== null) {
          map.setFeatureState({ source: 'transports', id: hoveredIdRef.current }, { hovered: false });
          hoveredIdRef.current = null;
        }
      };
      map.on('mouseleave', 'transports-2d-icons', clearHover);
      map.on('mouseleave', 'transports-layer', clearHover);
      map.on('mouseleave', 'transports-3d-layer', clearHover);

      map.on('click', (e) => {
        if (propsRef.current.chaosPlacementMode && propsRef.current.onDropChaosZone) {
          propsRef.current.onDropChaosZone({
            type: propsRef.current.chaosPlacementMode,
            centerLat: Number(e.lngLat.lat.toFixed(5)),
            centerLng: Number(e.lngLat.lng.toFixed(5))
          });
          return;
        }

        const features = map.queryRenderedFeatures(e.point, { layers: interactiveLayers });
        if (features.length > 0) {
          const hit = features[0];
          if (propsRef.current.onSelectTransport) {
            const clickedId = Number(hit.properties?.transportId ?? hit.id);
            propsRef.current.onSelectTransport(clickedId);
          }
        } else if (propsRef.current.selectedTransportId && propsRef.current.onSelectTransport) {
          propsRef.current.onSelectTransport(null);
        }
      });

      let vpTimer;
      const syncViewport = () => {
        if (!propsRef.current.enableViewportStreaming) return;
        clearTimeout(vpTimer);
        vpTimer = setTimeout(() => {
          const b = map.getBounds();
          updateViewport({
            west: b.getWest(),
            south: b.getSouth(),
            east: b.getEast(),
            north: b.getNorth(),
            zoom: map.getZoom()
          });
        }, 140);
      };
      map.on('moveend', syncViewport);

      readyRef.current = true;
      setMapReady(true);
      syncViewport();
    });

    mapRef.current = map;

    return () => {
      readyRef.current = false;
      setMapReady(false);
      map.remove();
      mapRef.current = null;
    };
  }, []);

  // Cursor feedback when placing chaos zone
  useEffect(() => {
    const map = mapRef.current;
    if (!map) return;
    map.getCanvas().style.cursor = chaosPlacementMode ? 'crosshair' : '';
  }, [chaosPlacementMode]);

  // Update GPU selection feature state on selection change
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !readyRef.current || !map.getSource('transports')) return;

    for (const [id] of activeBufferRef.current) {
      map.setFeatureState({ source: 'transports', id }, { selected: id === selectedTransportId });
    }
  }, [selectedTransportId, activeBufferRef, mapReady]);

  // Clear cluster numbers so zoomed-out top-down view displays vehicles directly
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !readyRef.current) return;
    const src = map.getSource('fleet-clusters');
    if (src) src.setData({ type: 'FeatureCollection', features: [] });
  }, [clusters, mapReady]);

  // Sync Chaos Zones GeoJSON
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !readyRef.current) return;
    const src = map.getSource('chaos-zones');
    if (!src) return;

    src.setData({
      type: 'FeatureCollection',
      features: (chaosZones || []).map((z) => ({
        type: 'Feature',
        id: z.id,
        properties: { id: z.id, type: z.type, severity: z.severity },
        geometry: {
          type: 'Polygon',
          coordinates: createCirclePolygon(z.centerLng, z.centerLat, z.radiusKm)
        }
      }))
    });
  }, [chaosZones, mapReady]);

  // Sync background fleet corridors
  const routeSignature = hideBackgroundRoutes
    ? 'hidden'
    : (transports || [])
        .filter((t) => (!filterTransportIds || filterTransportIds.includes(t.id)) && t.activeRoute?.length >= 2)
        .map((t) => `${t.id}:${t.activeRoute.length}`)
        .join(',');

  useEffect(() => {
    const map = mapRef.current;
    if (!map || !readyRef.current) return;
    const src = map.getSource('all-routes');
    if (!src) return;

    if (hideBackgroundRoutes) {
      src.setData({ type: 'FeatureCollection', features: [] });
      return;
    }

    const rawFiltered = (transports || []).filter(
      (t) => (!filterTransportIds || filterTransportIds.includes(t.id)) && t.activeRoute?.length >= 2
    );

    // At large global fleet scale (360+ vehicles), render routes selectively unless filtered
    const routeList =
      rawFiltered.length > 60 && !filterTransportIds
        ? rawFiltered
            .filter(
              (t) =>
                t.id === selectedTransportId ||
                Boolean(t.activeTrackingId) ||
                t.status === 'Delayed' ||
                t.status === 'Rerouting'
            )
            .concat(rawFiltered.slice(0, 36))
            .slice(0, 72)
        : rawFiltered;

    const features = routeList.map((t) => ({
      type: 'Feature',
      properties: { id: t.id, type: t.type },
      geometry: { type: 'LineString', coordinates: t.activeRoute }
    }));

    src.setData({ type: 'FeatureCollection', features });
  }, [routeSignature, chaosZones, hideBackgroundRoutes, selectedTransportId, mapReady]);

  // Sync Active & Alternative Route Polylines
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !readyRef.current) return;
    const primarySrc = map.getSource('route-primary');
    const altSrc = map.getSource('route-alt');
    if (!primarySrc || !altSrc) return;

    primarySrc.setData({
      type: 'FeatureCollection',
      features:
        activeRoute && activeRoute.length >= 2
          ? [
              {
                type: 'Feature',
                geometry: { type: 'LineString', coordinates: activeRoute }
              }
            ]
          : []
    });

    altSrc.setData({
      type: 'FeatureCollection',
      features:
        showAlternativeRoute && alternativeRoute && alternativeRoute.length >= 2
          ? [
              {
                type: 'Feature',
                geometry: { type: 'LineString', coordinates: alternativeRoute }
              }
            ]
          : []
    });
  }, [activeRoute, alternativeRoute, showAlternativeRoute, mapReady]);

  // Fly to searched place & show marker
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !readyRef.current) return;
    const placeSrc = map.getSource('searched-place');

    if (!flyToTarget) {
      if (placeSrc) placeSrc.setData({ type: 'FeatureCollection', features: [] });
      return;
    }

    if (placeSrc) {
      placeSrc.setData({
        type: 'FeatureCollection',
        features:
          flyToTarget.showPin === false
            ? []
            : [
                {
                  type: 'Feature',
                  properties: { label: flyToTarget.label || 'Searched Location' },
                  geometry: { type: 'Point', coordinates: [flyToTarget.lng, flyToTarget.lat] }
                }
              ]
      });
    }

    map.flyTo({
      center: [flyToTarget.lng, flyToTarget.lat],
      zoom: flyToTarget.zoom ?? 11.5,
      pitch: flyToTarget.pitch ?? 25,
      duration: 1000
    });
  }, [flyToTarget, mapReady]);

  // Focus camera on a vehicle selected from Vehicle Search list
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !readyRef.current || !focusTransportSignal?.id) return;
    const entry = activeBufferRef.current.get(focusTransportSignal.id);
    if (!entry) return;

    const modeDef = resolveTransportMode(entry.data.type);
    map.flyTo({
      center: [entry.nextLng, entry.nextLat],
      zoom: modeDef.focusZoom,
      pitch: modeDef.chasePitch,
      duration: 950
    });
  }, [focusTransportSignal, activeBufferRef]);

  // Fly into Follow-Cam pitch when locked (data-driven across all modes)
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !readyRef.current || !followTransportId) {
      isFlyingToTargetRef.current = false;
      followCamStateRef.current.initialized = false;
      return;
    }
    const entry = activeBufferRef.current.get(followTransportId);
    if (!entry) return;

    const modeDef = resolveTransportMode(entry.data.type);
    const targetZoom = followZoom ?? modeDef.chaseZoom;
    const targetPitch = modeDef.chasePitch;

    isFlyingToTargetRef.current = true;
    followCamStateRef.current = {
      lng: entry.nextLng,
      lat: entry.nextLat,
      bearing: entry.nextHeading || 0,
      initialized: true
    };

    const onMoveEnd = () => {
      isFlyingToTargetRef.current = false;
    };
    map.once('moveend', onMoveEnd);

    map.easeTo({
      center: [entry.nextLng, entry.nextLat],
      zoom: targetZoom,
      pitch: targetPitch,
      bearing: entry.nextHeading || 0,
      duration: 850
    });

    return () => {
      map.off('moveend', onMoveEnd);
    };
  }, [followTransportId, activeBufferRef, transports.length, mapReady, followZoom]);

  // 60 FPS Follow-Cam + Click-Activated 3D Extrusion + Numeric Zoom HUD
  useEffect(() => {
    let rafId;
    let lastFrameTime = performance.now();
    let lastGeoJsonPush = 0;
    let lastHudPush = 0;
    let lastHudZoom = -1;
    let lastBatchToken = 0;
    let lastZoom = -1;
    let lastHeroKey = '';
    let lastFilterKey = '';

    const frame = (now) => {
      const dtSec = Math.min(0.1, Math.max(0.001, (now - lastFrameTime) / 1000));
      lastFrameTime = now;

      const map = mapRef.current;
      if (map && readyRef.current) {
        const src = map.getSource('transports');
        const src3d = map.getSource('transports-3d');
        if (src && src3d) {
          const currentZoom = map.getZoom();
          const zoomChanged = Math.abs(currentZoom - lastZoom) > 0.04;
          const filterIds = propsRef.current.filterTransportIds;
          const filterKey = filterIds ? filterIds.join(',') : 'ALL';
          const followId = propsRef.current.followTransportId;
          const selectedId = propsRef.current.selectedTransportId;
          const heroKey = `${selectedId ?? 'NONE'}:${followId ?? 'NONE'}`;

          let maxUpdatedAt = 0;
          let anyInMotion = false;
          for (const [, item] of activeBufferRef.current) {
            if (item.updatedAt > maxUpdatedAt) maxUpdatedAt = item.updatedAt;
            if (now - item.updatedAt < 2050) anyInMotion = true;
          }

          const shouldPushGeoJson =
            now - lastGeoJsonPush >= 45 &&
            (anyInMotion ||
              maxUpdatedAt !== lastBatchToken ||
              zoomChanged ||
              heroKey !== lastHeroKey ||
              filterKey !== lastFilterKey);

          const features = shouldPushGeoJson ? [] : null;
          const features3d = shouldPushGeoJson ? [] : null;
          let hero3dCount = 0;
          const streaming = Boolean(propsRef.current.enableViewportStreaming);
          const bounds = features && currentZoom >= 4.5 ? map.getBounds() : null;
          const minLng = bounds ? bounds.getWest() - 4.0 : -180;
          const maxLng = bounds ? bounds.getEast() + 4.0 : 180;
          const minLat = bounds ? bounds.getSouth() - 3.0 : -90;
          const maxLat = bounds ? bounds.getNorth() + 3.0 : 90;

          for (const [id, item] of activeBufferRef.current) {
            if (filterIds && !filterIds.includes(id)) continue;

            const t = Math.min(1, Math.max(0, (now - item.updatedAt) / 2000));
            const lat = item.prevLat + (item.nextLat - item.prevLat) * t;
            const lng = item.prevLng + (item.nextLng - item.prevLng) * t;
            const heading = shortestAngleLerp(item.prevHeading, item.nextHeading, t);
            const delayed = item.data.status === 'Delayed' || item.data.status === 'Rerouting';
            const isHero = id === selectedId || id === followId;

            if (features) {
              // Render actual vehicle sprites at all zoom levels (viewport-culled when zoomed in for locked 60 FPS)
              const offscreen =
                bounds && !isHero && (lng < minLng || lng > maxLng || lat < minLat || lat > maxLat);

              if (!offscreen) {
                features.push({
                  type: 'Feature',
                  id,
                  properties: {
                    id,
                    callsign: item.data.callsign || `${item.data.type}-${id}`,
                    type: item.data.type,
                    heading,
                    iconKey: resolve2DIconKey(item.data.type, delayed),
                    delayed,
                    isHero
                  },
                  geometry: {
                    type: 'Point',
                    coordinates: [lng, lat]
                  }
                });

                // Only clicked/selected or followed vehicle extrudes in full 3D
                if (isHero) {
                  hero3dCount++;
                  features3d.push(
                    ...buildVehicle3DFeatures(id, lng, lat, heading, item.data.type, delayed, currentZoom, false)
                  );
                }
              }
            }

            if (followId === id && !isFlyingToTargetRef.current) {
              const cam = followCamStateRef.current;
              if (!cam.initialized) {
                cam.lng = lng;
                cam.lat = lat;
                cam.bearing = heading;
                cam.initialized = true;
              } else {
                const posAlpha = 1 - Math.exp(-14 * dtSec);
                const rotAlpha = 1 - Math.exp(-4.5 * dtSec);
                cam.lng += (lng - cam.lng) * posAlpha;
                cam.lat += (lat - cam.lat) * posAlpha;
                cam.bearing = shortestAngleLerp(cam.bearing, heading, rotAlpha);
              }

              const chaseMode = resolveTransportMode(item.data.type);
              map.jumpTo({
                center: [cam.lng, cam.lat],
                bearing: cam.bearing,
                pitch: chaseMode.chasePitch
              });
            }
          }

          if (features) {
            lastGeoJsonPush = now;
            lastBatchToken = maxUpdatedAt;
            lastZoom = currentZoom;
            lastHeroKey = heroKey;
            lastFilterKey = filterKey;

            src.setData({ type: 'FeatureCollection', features });
            src3d.setData({ type: 'FeatureCollection', features: features3d });

            if (now - lastHudPush >= 220 || Math.abs(currentZoom - lastHudZoom) >= 0.03) {
              lastHudPush = now;
              lastHudZoom = currentZoom;
              setMapHud({
                zoom: currentZoom,
                active3d: hero3dCount,
                total: features.length
              });
            }
          } else if (Math.abs(currentZoom - lastHudZoom) >= 0.03 && now - lastHudPush >= 100) {
            lastHudPush = now;
            lastHudZoom = currentZoom;
            setMapHud((prev) => ({ ...prev, zoom: currentZoom }));
          }
        }
      }

      rafId = requestAnimationFrame(frame);
    };

    rafId = requestAnimationFrame(frame);
    return () => cancelAnimationFrame(rafId);
  }, [activeBufferRef]);

  return (
    <div className="relative w-full h-full">
      <div ref={containerRef} className="w-full h-full" />

      {/* Live Numeric Zoom & 3D LOD Telemetry Readout */}
      <div
        data-testid="map-zoom-badge"
        className="absolute bottom-14 sm:bottom-3 right-3 z-10 bg-[#141416]/95 border border-[#27272A] rounded-lg px-2.5 py-1.5 text-[11px] text-[#A1A1AA] flex items-center gap-2 pointer-events-none shadow-lg"
      >
        <span className="font-semibold text-[#FFB500] tabular-nums">
          Zoom {mapHud.zoom.toFixed(2)}x
        </span>
        <span className="text-[#52525B]">|</span>
        <span className="tabular-nums">
          {mapHud.active3d} 3D /{' '}
          {(enableViewportStreaming && fleetStats?.totalTransports > 0
            ? fleetStats.totalTransports
            : mapHud.total
          ).toLocaleString()}{' '}
          Live
        </span>
      </div>

      {chaosPlacementMode && (
        <div className="absolute top-4 left-1/2 -translate-x-1/2 bg-[#141416] text-[#FFB500] text-xs font-medium px-3.5 py-2 rounded-lg border border-[#FFB500] pointer-events-none">
          Click anywhere on the map to deploy a {chaosPlacementMode === 'Storm' ? 'Storm Zone' : 'Traffic Bottleneck'}
        </div>
      )}
    </div>
  );
}
