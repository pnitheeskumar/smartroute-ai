import apiClient from './apiClient';

export const delayPredictionService = {
  getForShipment: async (shipmentId) => (await apiClient.get(`/delayprediction/shipment/${shipmentId}`)).data,
  predict: async (payload) => (await apiClient.post('/delayprediction/predict', payload)).data
};
