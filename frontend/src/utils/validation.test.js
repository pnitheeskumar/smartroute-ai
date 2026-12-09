import test from 'node:test';
import assert from 'node:assert/strict';
import {
  extractApiError,
  validateAvailabilityWindow,
  validateCallsign,
  validateEmail,
  validateFullName,
  validateFutureDate,
  validateLicenseNumber,
  validatePassword,
  validateServerUrl,
  validateTextLength,
  validateTrackingId,
  validateWeightKg
} from './validation.js';

test('validateEmail rejects blank/invalid and accepts valid email', () => {
  assert.ok(validateEmail(''));
  assert.ok(validateEmail('   '));
  assert.ok(validateEmail('not-an-email'));
  assert.ok(validateEmail('user@domain'));
  assert.equal(validateEmail('admin@smartroute.ai'), '');
});

test('validatePassword enforces length, letter+digit, and no edge spaces', () => {
  assert.ok(validatePassword(''));
  assert.ok(validatePassword('short'));
  assert.ok(validatePassword('abcdef'));
  assert.ok(validatePassword('123456'));
  assert.ok(validatePassword(' Demo123'));
  assert.equal(validatePassword('Demo@1234'), '');
  assert.equal(validatePassword('', { required: false }), '');
});

test('validateFullName enforces 2..120 non-whitespace chars', () => {
  assert.ok(validateFullName('   '));
  assert.ok(validateFullName('A'));
  assert.equal(validateFullName('Jane Doe'), '');
});

test('validateTrackingId enforces alphanumeric/hyphen 3..32 format', () => {
  assert.ok(validateTrackingId(''));
  assert.ok(validateTrackingId('ab'));
  assert.ok(validateTrackingId('SR 2026!'));
  assert.equal(validateTrackingId('SR-2026-8841'), '');
});

test('validateCallsign and validateLicenseNumber enforce constraints', () => {
  assert.equal(validateCallsign('', { required: false }), '');
  assert.ok(validateCallsign('', { required: true }));
  assert.ok(validateCallsign('A'));
  assert.ok(validateCallsign('BAD CALL!'));
  assert.equal(validateCallsign('TRK-UPS-01', { required: true }), '');

  assert.ok(validateLicenseNumber('AB'));
  assert.equal(validateLicenseNumber('CDL-12345'), '');
});

test('validateAvailabilityWindow and validateFutureDate reject invalid schedules', () => {
  assert.ok(validateAvailabilityWindow('  '));
  assert.ok(validateAvailabilityWindow('ab'));
  assert.equal(validateAvailabilityWindow('Weekdays 14:00 - 18:00'), '');

  assert.ok(validateFutureDate(''));
  assert.ok(validateFutureDate('2020-01-01T10:00'));
  const future = new Date(Date.now() + 2 * 24 * 60 * 60 * 1000).toISOString().slice(0, 16);
  assert.equal(validateFutureDate(future), '');
});

test('validateWeightKg, validateServerUrl, validateTextLength, extractApiError', () => {
  assert.ok(validateWeightKg(0));
  assert.ok(validateWeightKg(-5));
  assert.ok(validateWeightKg(600000));
  assert.equal(validateWeightKg(650), '');

  assert.equal(validateServerUrl(''), '');
  assert.ok(validateServerUrl('ftp://example.com'));
  assert.equal(validateServerUrl('http://10.0.2.2:5000'), '');

  assert.ok(validateTextLength('', 'Dock', { required: true, min: 2 }));
  assert.equal(validateTextLength('Bay 4', 'Dock', { required: true, min: 2 }), '');

  assert.equal(extractApiError({ response: { data: { message: 'Bad field' } } }), 'Bad field');
  assert.equal(
    extractApiError({ response: { data: { errors: { Email: ['Invalid email.'] } } } }),
    'Invalid email.'
  );
});
