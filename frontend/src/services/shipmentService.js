import apiClient from './apiClient';

export const shipmentService = {
  getAll: async () => (await apiClient.get('/shipment')).data,
  getById: async (id) => (await apiClient.get(`/shipment/${id}`)).data,
  getByTrackingId: async (trackingId) => (await apiClient.get(`/shipment/track/${encodeURIComponent(trackingId)}`)).data,
  getPublicByTrackingId: async (trackingId) =>
    (await apiClient.get(`/shipment/public/${encodeURIComponent(trackingId)}`)).data,
  create: async (payload) => (await apiClient.post('/shipment', payload)).data,
  updateStatus: async (id, payload) => (await apiClient.patch(`/shipment/${id}/status`, payload)).data,
  updateAvailability: async (id, availabilityWindow) =>
    (await apiClient.post(`/shipment/${id}/availability`, { availabilityWindow })).data,
  requestReschedule: async (id, requestedDeliveryUtc, note) =>
    (await apiClient.post(`/shipment/${id}/reschedule`, { requestedDeliveryUtc, note })).data
};
