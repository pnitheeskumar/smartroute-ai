const EMAIL_REGEX = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/;
const TRACKING_ID_REGEX = /^[A-Za-z0-9-]{3,32}$/;
const CALLSIGN_REGEX = /^[A-Za-z0-9-_]{2,48}$/;

export function validateEmail(value) {
  const trimmed = String(value ?? '').trim();
  if (!trimmed) return 'Email address is required.';
  if (trimmed.length > 180) return 'Email address must be at most 180 characters.';
  if (!EMAIL_REGEX.test(trimmed)) return 'Please enter a valid email address.';
  return '';
}

export function validatePassword(value, { required = true } = {}) {
  const raw = String(value ?? '');
  if (!raw) return required ? 'Password is required.' : '';
  if (raw !== raw.trim()) return 'Password cannot start or end with spaces.';
  if (raw.length < 6 || raw.length > 100) {
    return 'Password must be between 6 and 100 characters.';
  }
  if (!/[A-Za-z]/.test(raw) || !/\d/.test(raw)) {
    return 'Password must include at least one letter and one number.';
  }
  return '';
}

export function validateFullName(value) {
  const trimmed = String(value ?? '').trim();
  if (!trimmed) return 'Full name is required.';
  if (trimmed.length < 2) return 'Full name must be at least 2 characters.';
  if (trimmed.length > 120) return 'Full name must be at most 120 characters.';
  return '';
}

export function validateTrackingId(value) {
  const trimmed = String(value ?? '').trim();
  if (!trimmed) return 'Please enter a tracking ID.';
  if (!TRACKING_ID_REGEX.test(trimmed)) {
    return 'Tracking ID must be 3–32 letters, numbers, or hyphens (e.g. SR-2026-8841).';
  }
  return '';
}

export function validateCallsign(value, { required = false } = {}) {
  const trimmed = String(value ?? '').trim();
  if (!trimmed) return required ? 'Callsign is required.' : '';
  if (!CALLSIGN_REGEX.test(trimmed)) {
    return 'Callsign must be 2–48 letters, numbers, hyphens, or underscores.';
  }
  return '';
}

export function validateLicenseNumber(value) {
  const trimmed = String(value ?? '').trim();
  if (!trimmed) return 'License ID is required.';
  if (trimmed.length < 3 || trimmed.length > 48) {
    return 'License ID must be between 3 and 48 characters.';
  }
  return '';
}

export function validateAvailabilityWindow(value) {
  const trimmed = String(value ?? '').trim();
  if (!trimmed) return 'Please enter a delivery availability window.';
  if (trimmed.length < 3) return 'Availability window must be at least 3 characters.';
  if (trimmed.length > 160) return 'Availability window must be at most 160 characters.';
  return '';
}

export function validateFutureDate(value) {
  const raw = String(value ?? '').trim();
  if (!raw) return 'Please choose a reschedule date and time.';
  const parsed = new Date(raw);
  if (Number.isNaN(parsed.getTime())) return 'Invalid date and time format.';
  const now = Date.now();
  if (parsed.getTime() <= now) return 'Reschedule date and time must be in the future.';
  const maxMs = now + 180 * 24 * 60 * 60 * 1000;
  if (parsed.getTime() > maxMs) return 'Reschedule date cannot exceed 180 days in the future.';
  return '';
}

export function validateWeightKg(value) {
  const num = Number(value);
  if (!Number.isFinite(num) || num < 0.1 || num > 500000) {
    return 'Weight must be between 0.1 kg and 500,000 kg.';
  }
  return '';
}

export function validateServerUrl(value) {
  const trimmed = String(value ?? '').trim();
  if (!trimmed) return '';
  const hasScheme = /^[a-zA-Z][a-zA-Z0-9+.-]*:\/\//.test(trimmed);
  const candidate = hasScheme ? trimmed : `http://${trimmed}`;
  try {
    const parsed = new URL(candidate);
    if (!['http:', 'https:'].includes(parsed.protocol) || !parsed.hostname) {
      return 'Enter a valid http:// or https:// server URL.';
    }
    return '';
  } catch {
    return 'Enter a valid http:// or https:// server URL.';
  }
}

export function validateTextLength(value, label, { required = false, min = 1, max = 200 } = {}) {
  const trimmed = String(value ?? '').trim();
  if (!trimmed) return required ? `${label} is required.` : '';
  if (trimmed.length < min) return `${label} must be at least ${min} characters.`;
  if (trimmed.length > max) return `${label} must be at most ${max} characters.`;
  return '';
}

export function extractApiError(err, fallback = 'Operation failed.') {
  const data = err?.response?.data;
  if (typeof data?.message === 'string' && data.message.trim()) {
    return data.message;
  }
  if (data?.errors && typeof data.errors === 'object') {
    const first = Object.values(data.errors).flat().find((v) => typeof v === 'string' && v.trim());
    if (first) return first;
  }
  return err?.message || fallback;
}
