import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

export default defineConfig({
  plugins: [react(), tailwindcss()],
  build: {
    chunkSizeWarningLimit: 1100,
    rollupOptions: {
      output: {
        manualChunks: {
          'react-vendor': ['react', 'react-dom', 'react-router-dom'],
          maplibre: ['maplibre-gl'],
          charts: ['recharts'],
          'app-vendor': ['axios', '@microsoft/signalr', 'lucide-react']
        }
      }
    }
  },
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: process.env.VITE_API_TARGET || 'http://localhost:5000',
        changeOrigin: true
      },
      '/hubs': {
        target: process.env.VITE_API_TARGET || 'http://localhost:5000',
        ws: true,
        changeOrigin: true
      }
    }
  }
});
