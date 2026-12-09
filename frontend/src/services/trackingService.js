import apiClient from './apiClient';

export const trackingService = {
  getSimulationState: async () => (await apiClient.get('/simulation/state')).data,
  getHubs: async () => (await apiClient.get('/simulation/hubs')).data,
  getFleetStats: async () => (await apiClient.get('/simulation/stats')).data,
  getTelemetry: async () => (await apiClient.get('/simulation/telemetry')).data,
  getFrame: async (params) => (await apiClient.get('/simulation/frame', { params })).data,
  getCompactFrame: async () => (await apiClient.get('/simulation/compact-frame')).data,
  getTransportById: async (id) => (await apiClient.get(`/transports/${id}`)).data,
  searchFleet: async (q, mode = 'All', limit = 50) =>
    (await apiClient.get('/simulation/search', { params: { q, mode, limit } })).data,
  startSimulation: async () => (await apiClient.post('/simulation/start')).data,
  pauseSimulation: async () => (await apiClient.post('/simulation/pause')).data,
  resetSimulation: async () => (await apiClient.post('/simulation/reset')).data,
  setSpeed: async (multiplier) => (await apiClient.post('/simulation/speed', { multiplier })).data,
  addChaosZone: async (payload) => (await apiClient.post('/simulation/chaos-zone', payload)).data,
  removeChaosZone: async (id) => (await apiClient.delete(`/simulation/chaos-zone/${id}`)).data
};
