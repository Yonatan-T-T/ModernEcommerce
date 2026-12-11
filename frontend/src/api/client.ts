import axios from 'axios';

/** Backend origin (e.g. the Azure app). Empty in development, where Vite proxies /api. */
export const API_ORIGIN = (import.meta.env.VITE_API_BASE_URL ?? '').trim().replace(/\/+$/, '');

const api = axios.create({
  baseURL: `${API_ORIGIN}/api`,
  timeout: 15000,
  headers: {
    'Content-Type': 'application/json',
  },
});

// Set initial token if already stored
const initialToken = localStorage.getItem('lumina_token');
if (initialToken) {
  api.defaults.headers.common['Authorization'] = `Bearer ${initialToken}`;
}

api.interceptors.request.use((config) => {
  const token = localStorage.getItem('lumina_token');
  if (token) {
    if (config.headers) {
      config.headers.Authorization = `Bearer ${token}`;
    }
  } else {
    if (config.headers?.Authorization) {
      delete config.headers.Authorization;
    }
    delete api.defaults.headers.common['Authorization'];
  }
  return config;
});

api.interceptors.response.use(
  (response) => response,
  (error) => {
    if (!error.response) {
      window.dispatchEvent(
        new CustomEvent('lumina-network-error', {
          detail:
            error.code === 'ECONNABORTED'
              ? 'Request timed out on a slow connection. Please try again.'
              : 'Network connection lost. Please check your internet and try again.',
        })
      );
    } else if (error.response?.status === 401) {
      const isAuthUrl =
        error.config?.url?.includes('/auth/login') ||
        error.config?.url?.includes('/auth/register') ||
        error.config?.url?.includes('/auth/telegram');
      if (!isAuthUrl && localStorage.getItem('lumina_token')) {
        localStorage.removeItem('lumina_token');
        localStorage.removeItem('lumina_user');
        delete api.defaults.headers.common['Authorization'];
        window.dispatchEvent(new Event('lumina-auth-expired'));
      }
    }
    return Promise.reject(error);
  }
);

export default api;
