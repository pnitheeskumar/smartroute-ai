import apiClient from './apiClient';

export const driverService = {
  getMeta: async () => (await apiClient.get('/driver/meta')).data,
  startShift: async (payload) => (await apiClient.post('/driver/shift/start', payload)).data,
  endShift: async (transportId) => (await apiClient.post('/driver/shift/end', { transportId })).data,
  reportIncident: async (payload) => (await apiClient.post('/driver/incident', payload)).data
};
