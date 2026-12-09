import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Shield } from 'lucide-react';
import { useAuth } from '../../context/AuthContext';
import {
  extractApiError,
  validateEmail,
  validateFullName,
  validatePassword
} from '../../utils/validation';

export default function Register() {
  const { register } = useAuth();
  const navigate = useNavigate();
  const [fullName, setFullName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [role, setRole] = useState('Customer');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  const handleSubmit = async (e) => {
    e.preventDefault();
    setError('');

    const validationError =
      validateFullName(fullName) ||
      validateEmail(email) ||
      validatePassword(password) ||
      (!['Customer', 'Driver'].includes(role) ? 'Account type must be Customer or Driver.' : '');
    if (validationError) {
      setError(validationError);
      return;
    }

    setBusy(true);
    try {
      const user = await register(fullName.trim(), email.trim(), password, role);
      navigate(user.role === 'Driver' ? '/driver' : '/customer');
    } catch (err) {
      setError(extractApiError(err, 'Registration failed.'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="min-h-screen bg-[#0A0A0B] flex items-center justify-center p-4">
      <div className="w-full max-w-md bg-[#141416] border border-[#27272A] rounded-[12px] p-8">
        <div className="flex items-center gap-2.5 mb-6">
          <div className="w-8 h-8 rounded-lg bg-[#FFB500] flex items-center justify-center">
            <Shield className="w-4 h-4 text-[#0A0A0B]" />
          </div>
          <span className="text-sm font-semibold text-[#FAFAFA]">
            SmartRoute <span className="text-[#FFB500]">AI</span>
          </span>
        </div>

        <h1 className="text-xl font-semibold text-[#FAFAFA]">Create Account</h1>
        <p className="text-xs text-[#A1A1AA] mt-1">Register for shipment tracking or fleet dispatch.</p>

        {error && (
          <div className="mt-4 p-3 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-xs text-[#FCA5A5]">
            {error}
          </div>
        )}

        <form onSubmit={handleSubmit} className="mt-5 space-y-4">
          <div>
            <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Full Name</label>
            <input
              type="text"
              required
              value={fullName}
              onChange={(e) => setFullName(e.target.value)}
              className="w-full px-3 py-2 text-sm bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
            />
          </div>

          <div>
            <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Email</label>
            <input
              type="email"
              required
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              className="w-full px-3 py-2 text-sm bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
            />
          </div>

          <div>
            <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Password</label>
            <input
              type="password"
              required
              minLength={6}
              maxLength={100}
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              className="w-full px-3 py-2 text-sm bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
            />
            <p className="mt-1 text-[11px] text-[#71717A]">
              6–100 characters with at least one letter and one number.
            </p>
          </div>

          <div>
            <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Account Type</label>
            <select
              value={role}
              onChange={(e) => setRole(e.target.value)}
              className="w-full px-3 py-2 text-sm bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
            >
              <option value="Customer">Customer (Parcel Tracking)</option>
              <option value="Driver">Driver (Fleet Dispatch)</option>
            </select>
          </div>

          <button
            type="submit"
            disabled={busy}
            className="w-full py-2.5 px-4 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-sm font-semibold hover:bg-[#E5A200] disabled:opacity-60"
          >
            {busy ? 'Creating Account...' : 'Create Account'}
          </button>
        </form>

        <p className="mt-5 text-xs text-center text-[#A1A1AA]">
          Already registered?{' '}
          <Link to="/login" className="font-medium text-[#FFB500] hover:underline">
            Sign in
          </Link>
        </p>
      </div>
    </div>
  );
}
