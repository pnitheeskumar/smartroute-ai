import { createContext, useContext, useEffect, useRef, useState, useCallback } from 'react';
import * as signalR from '@microsoft/signalr';
import { useAuth } from './AuthContext';
import { getAccessToken } from '../services/apiClient';
import { getSignalRHubUrl } from '../services/serverConfig';
import { trackingService } from '../services/trackingService';
import { notificationService } from '../services/notificationService';

const SignalRContext = createContext(null);

const DEFAULT_VIEWPORT = {
  west: -180,
  south: -85,
  east: 180,
  north: 85,
  zoom: 1.45,
  modeFilter: 'All',
  selectedId: null
};

export function SignalRProvider({ children }) {
  const { user } = useAuth();
  const [transports, setTransports] = useState([]);
  const [clusters, setClusters] = useState([]);
  const [disruptedSample, setDisruptedSample] = useState([]);
  const [fleetStats, setFleetStats] = useState({
    totalTransports: 0,
    truckCount: 0,
    shipCount: 0,
    flightCount: 0,
    delayedCount: 0,
    modeCounts: {},
    avgSpeedByMode: {},
    delayedByMode: {}
  });
  const [chaosZones, setChaosZones] = useState([]);
  const [simState, setSimState] = useState({ isRunning: true, timeMultiplier: 1, tickCount: 0 });
  const [notifications, setNotifications] = useState([]);
  const [delayAlerts, setDelayAlerts] = useState([]);
  const [connected, setConnected] = useState(false);

  // Interpolation store read by Global3DMap at 60 FPS without React re-renders
  const telemetryBufferRef = useRef(new Map());
  const connectionRef = useRef(null);
  const viewportRef = useRef({ ...DEFAULT_VIEWPORT });

  const ingestBatch = useCallback((batch) => {
    const now = performance.now();
    const buf = telemetryBufferRef.current;
    const mergedBatch = [];
    const activeIds = new Set();

    for (const rawItem of batch || []) {
      const item = Array.isArray(rawItem)
        ? {
            id: rawItem[0],
            type: rawItem[1],
            lat: rawItem[2],
            lng: rawItem[3],
            heading: rawItem[4],
            speedKmh: rawItem[5],
            status: rawItem[6],
            activeHazardType: rawItem[7] || null,
            routeEpoch: rawItem[8] ?? 0,
            callsign: rawItem[9] || `${rawItem[1]}-${rawItem[0]}`
          }
        : rawItem;
      activeIds.add(item.id);
      const existing = buf.get(item.id)?.data;
      const mergedData = existing
        ? {
            ...existing,
            ...item,
            activeRoute: item.activeRoute ?? existing.activeRoute ?? null,
            alternativeRoute: item.alternativeRoute ?? existing.alternativeRoute ?? null
          }
        : {
            ...item,
            activeRoute: item.activeRoute ?? null,
            alternativeRoute: item.alternativeRoute ?? null
          };
      mergedBatch.push(mergedData);

      const prevEntry = buf.get(item.id);
      const sameRouteEpoch =
        prevEntry &&
        (prevEntry.routeEpoch === undefined ||
          item.routeEpoch === undefined ||
          prevEntry.routeEpoch === item.routeEpoch);
      const smallJump =
        prevEntry &&
        Math.abs(prevEntry.nextLat - item.lat) <= 1.5 &&
        Math.abs(prevEntry.nextLng - item.lng) <= 1.5;

      if (prevEntry && sameRouteEpoch && smallJump) {
        const elapsed = Math.min(1, (now - prevEntry.updatedAt) / 2000);
        const curLat = prevEntry.prevLat + (prevEntry.nextLat - prevEntry.prevLat) * elapsed;
        const curLng = prevEntry.prevLng + (prevEntry.nextLng - prevEntry.prevLng) * elapsed;
        buf.set(item.id, {
          prevLat: curLat,
          prevLng: curLng,
          prevHeading: prevEntry.nextHeading,
          nextLat: item.lat,
          nextLng: item.lng,
          nextHeading: item.heading,
          routeEpoch: item.routeEpoch ?? prevEntry.routeEpoch,
          updatedAt: now,
          data: mergedData
        });
      } else {
        // Snap immediately to the new route origin instead of interpolating across the globe
        buf.set(item.id, {
          prevLat: item.lat,
          prevLng: item.lng,
          prevHeading: item.heading,
          nextLat: item.lat,
          nextLng: item.lng,
          nextHeading: item.heading,
          routeEpoch: item.routeEpoch,
          updatedAt: now,
          data: mergedData
        });
      }
    }

    const selId = viewportRef.current.selectedId;
    for (const key of buf.keys()) {
      if (!activeIds.has(key) && key !== selId) buf.delete(key);
    }

    setTransports(mergedBatch);
  }, []);

  const ingestVehicle = useCallback((item) => {
    if (!item?.id) return;
    const now = performance.now();
    const buf = telemetryBufferRef.current;
    const existing = buf.get(item.id);
    const mergedData = {
      ...item,
      activeRoute: item.activeRoute ?? existing?.data?.activeRoute ?? null,
      alternativeRoute: item.alternativeRoute ?? existing?.data?.alternativeRoute ?? null
    };
    buf.set(item.id, {
      prevLat: existing ? existing.nextLat : item.lat,
      prevLng: existing ? existing.nextLng : item.lng,
      prevHeading: existing ? existing.nextHeading : item.heading,
      nextLat: item.lat,
      nextLng: item.lng,
      nextHeading: item.heading,
      updatedAt: now,
      data: mergedData
    });
    setTransports((prev) => {
      const idx = prev.findIndex((t) => t.id === item.id);
      if (idx >= 0) {
        const copy = [...prev];
        copy[idx] = mergedData;
        return copy;
      }
      return [mergedData, ...prev];
    });
  }, []);

  const ingestFrame = useCallback(
    (frame) => {
      if (!frame) return;
      if (frame.stats) setFleetStats(frame.stats);
      if (Array.isArray(frame.clusters)) setClusters(frame.clusters);
      if (Array.isArray(frame.disruptedSample)) setDisruptedSample(frame.disruptedSample);
      if (Array.isArray(frame.compact)) {
        ingestBatch(frame.compact);
      } else if (Array.isArray(frame.vehicles)) {
        ingestBatch(frame.vehicles);
      }
    },
    [ingestBatch]
  );

  const updateViewport = useCallback(
    (partial) => {
      const prev = viewportRef.current;
      const next = { ...prev, ...partial };
      viewportRef.current = next;
      const modeOrSelChanged =
        (prev.modeFilter || 'All') !== (next.modeFilter || 'All') ||
        (prev.selectedId ?? null) !== (next.selectedId ?? null);
      const conn = connectionRef.current;
      if (conn && conn.state === signalR.HubConnectionState.Connected) {
        if (modeOrSelChanged) {
          conn
            .invoke(
              'SubscribeViewport',
              next.west,
              next.south,
              next.east,
              next.north,
              next.zoom,
              next.modeFilter || 'All',
              next.selectedId ?? null
            )
            .catch(() => {});
        }
      } else if (user && modeOrSelChanged) {
        trackingService
          .getCompactFrame()
          .then(ingestFrame)
          .catch(() => {});
      }
    },
    [user, ingestFrame]
  );

  const refreshNotifications = useCallback(async () => {
    if (!user) return;
    try {
      const list = await notificationService.getMy();
      setNotifications(list);
    } catch {
      // ignore transient errors
    }
  }, [user]);

  const markNotificationRead = useCallback(async (id) => {
    await notificationService.markRead(id);
    setNotifications((prev) => prev.map((n) => (n.id === id ? { ...n, isRead: true } : n)));
  }, []);

  const refreshSimState = useCallback(async () => {
    if (!user) return;
    try {
      const [state, frame] = await Promise.all([
        trackingService.getSimulationState(),
        trackingService.getCompactFrame()
      ]);
      setSimState({
        isRunning: state.isRunning,
        timeMultiplier: state.timeMultiplier,
        tickCount: state.tickCount
      });
      setChaosZones(state.activeChaosZones || []);
      ingestFrame(frame);
    } catch {
      // ignore on unauthenticated
    }
  }, [user, ingestFrame]);

  useEffect(() => {
    if (!user) {
      setTransports([]);
      setClusters([]);
      setDisruptedSample([]);
      setChaosZones([]);
      setNotifications([]);
      setConnected(false);
      telemetryBufferRef.current.clear();
      connectionRef.current = null;
      return;
    }

    refreshSimState();
    refreshNotifications();

    const hubUrl = getSignalRHubUrl();
    const connection = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl, {
        accessTokenFactory: () => getAccessToken() || ''
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .configureLogging(signalR.LogLevel.Warning)
      .build();

    connectionRef.current = connection;

    connection.on('ReceiveTelemetryFrame', (frame) => {
      ingestFrame(frame);
    });

    connection.on('ReceiveCompactFrame', (frame) => {
      ingestFrame(frame);
    });

    connection.on('ReceiveTelemetryBatch', (batch) => {
      ingestBatch(batch);
    });

    connection.on('ReceiveChaosZones', (zones) => {
      setChaosZones(zones || []);
    });

    connection.on('ReceiveDelayAlert', (alert) => {
      setDelayAlerts((prev) => [{ ...alert, receivedAt: Date.now() }, ...prev].slice(0, 8));
    });

    connection.on('ReceiveNotification', (notif) => {
      setNotifications((prev) => [notif, ...prev].slice(0, 50));
    });

    connection.on('ReceiveRouteRefresh', () => {
      refreshSimState();
    });

    connection
      .start()
      .then(() => {
        setConnected(true);
        const vp = viewportRef.current;
        connection
          .invoke(
            'SubscribeViewport',
            vp.west,
            vp.south,
            vp.east,
            vp.north,
            vp.zoom,
            vp.modeFilter || 'All',
            vp.selectedId ?? null
          )
          .catch(() => {});
      })
      .catch(() => setConnected(false));

    connection.onreconnected(() => setConnected(true));
    connection.onclose(() => setConnected(false));

    return () => {
      connectionRef.current = null;
      connection.stop();
    };
  }, [user, ingestBatch, ingestFrame, refreshSimState, refreshNotifications]);

  return (
    <SignalRContext.Provider
      value={{
        transports,
        clusters,
        disruptedSample,
        fleetStats,
        chaosZones,
        simState,
        setSimState,
        notifications,
        delayAlerts,
        connected,
        telemetryBufferRef,
        ingestVehicle,
        updateViewport,
        refreshSimState,
        refreshNotifications,
        markNotificationRead
      }}
    >
      {children}
    </SignalRContext.Provider>
  );
}

export function useSignalR() {
  const ctx = useContext(SignalRContext);
  if (!ctx) throw new Error('useSignalR must be used inside SignalRProvider');
  return ctx;
}
