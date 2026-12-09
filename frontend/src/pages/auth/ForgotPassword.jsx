import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Shield } from 'lucide-react';
import { authService } from '../../services/authService';
import {
  extractApiError,
  validateEmail,
  validatePassword,
  validateTextLength
} from '../../utils/validation';

export default function ForgotPassword() {
  const [params] = useSearchParams();
  const [email, setEmail] = useState('');
  const [token, setToken] = useState(params.get('token') || '');
  const [newPassword, setNewPassword] = useState('');
  const [step, setStep] = useState(params.get('token') ? 'reset' : 'request');
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');

  const handleRequest = async (e) => {
    e.preventDefault();
    setError('');
    setMessage('');

    const emailErr = validateEmail(email);
    if (emailErr) {
      setError(emailErr);
      return;
    }

    try {
      const res = await authService.forgotPassword(email.trim());
      setMessage(res.message);
      if (res.demoResetToken) {
        setToken(res.demoResetToken);
      }
      setStep('reset');
    } catch (err) {
      setError(extractApiError(err, 'Unable to process reset request.'));
    }
  };

  const handleReset = async (e) => {
    e.preventDefault();
    setError('');
    setMessage('');

    const validationError =
      validateTextLength(token, 'Reset token', { required: true, min: 8, max: 256 }) ||
      validatePassword(newPassword);
    if (validationError) {
      setError(validationError);
      return;
    }

    try {
      const res = await authService.resetPassword(token.trim(), newPassword);
      setMessage(res.message);
    } catch (err) {
      setError(extractApiError(err, 'Password reset failed.'));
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

        <h1 className="text-xl font-semibold text-[#FAFAFA]">Password Recovery</h1>
        <p className="text-xs text-[#A1A1AA] mt-1">
          {step === 'request'
            ? 'Request a 15-minute reset token via email.'
            : 'Enter your reset token and new password.'}
        </p>

        {message && (
          <div className="mt-4 p-3 rounded-lg bg-[#052E16] border border-[#14532D] text-xs text-[#4ADE80]">
            {message}
          </div>
        )}
        {error && (
          <div className="mt-4 p-3 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-xs text-[#FCA5A5]">
            {error}
          </div>
        )}

        {step === 'request' ? (
          <form onSubmit={handleRequest} className="mt-5 space-y-4">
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
            <button
              type="submit"
              className="w-full py-2.5 px-4 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-sm font-semibold hover:bg-[#E5A200]"
            >
              Send Reset Token
            </button>
          </form>
        ) : (
          <form onSubmit={handleReset} className="mt-5 space-y-4">
            <div>
              <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Reset Token</label>
              <input
                type="text"
                required
                value={token}
                onChange={(e) => setToken(e.target.value)}
                className="w-full px-3 py-2 text-sm bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
              />
            </div>
            <div>
              <label className="block text-xs font-medium text-[#D4D4D8] mb-1">New Password</label>
              <input
                type="password"
                required
                minLength={6}
                value={newPassword}
                onChange={(e) => setNewPassword(e.target.value)}
                className="w-full px-3 py-2 text-sm bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg focus:outline-none focus:border-[#FFB500]"
              />
            </div>
            <button
              type="submit"
              className="w-full py-2.5 px-4 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-sm font-semibold hover:bg-[#E5A200]"
            >
              Reset Password
            </button>
          </form>
        )}

        <p className="mt-5 text-xs text-center text-[#A1A1AA]">
          <Link to="/login" className="font-medium text-[#FFB500] hover:underline">
            Back to sign in
          </Link>
        </p>
      </div>
    </div>
  );
}
