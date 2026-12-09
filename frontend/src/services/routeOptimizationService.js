import apiClient from './apiClient';

export const routeOptimizationService = {
  optimize: async (payload) => (await apiClient.post('/routeoptimization/optimize', payload)).data
};
