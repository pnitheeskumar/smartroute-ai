import apiClient from './apiClient';

export const adminService = {
  getKpis: async () => (await apiClient.get('/admin/kpis')).data,
  getAnalytics: async () => (await apiClient.get('/admin/analytics')).data,

  getDrivers: async () => (await apiClient.get('/admin/drivers')).data,
  createDriver: async (payload) => (await apiClient.post('/admin/drivers', payload)).data,
  updateDriver: async (id, payload) => (await apiClient.put(`/admin/drivers/${id}`, payload)).data,
  deleteDriver: async (id) => (await apiClient.delete(`/admin/drivers/${id}`)).data,

  getCustomers: async () => (await apiClient.get('/admin/customers')).data,
  createCustomer: async (payload) => (await apiClient.post('/admin/customers', payload)).data,
  updateCustomer: async (id, payload) => (await apiClient.put(`/admin/customers/${id}`, payload)).data,
  deleteCustomer: async (id) => (await apiClient.delete(`/admin/customers/${id}`)).data,

  getTransports: async (params = {}) => (await apiClient.get('/admin/transports', { params })).data,
  createTransport: async (payload) => (await apiClient.post('/admin/transports', payload)).data,
  updateTransport: async (id, payload) => (await apiClient.put(`/admin/transports/${id}`, payload)).data,
  deleteTransport: async (id) => (await apiClient.delete(`/admin/transports/${id}`)).data
};
