import apiClient from './apiClient';

export const notificationService = {
  getMy: async () => (await apiClient.get('/notification/my')).data,
  getForShipment: async (shipmentId) => (await apiClient.get(`/notification/shipment/${shipmentId}`)).data,
  markRead: async (id) => (await apiClient.patch(`/notification/${id}/read`)).data
};
