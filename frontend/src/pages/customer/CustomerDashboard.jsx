import { useEffect, useState } from 'react';
import { Search, Package, X } from 'lucide-react';
import RoleShell from '../../components/layout/RoleShell';
import LiveParcelTracker from './LiveParcelTracker';
import { shipmentService } from '../../services/shipmentService';
import { extractApiError, validateTrackingId } from '../../utils/validation';

export default function CustomerDashboard() {
  const [myTrackingIds, setMyTrackingIds] = useState([]);
  const [activeShipment, setActiveShipment] = useState(null);
  const [searchId, setSearchId] = useState('');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    shipmentService
      .getAll()
      .then((list) => {
        setMyTrackingIds(list.map((s) => s.trackingId));
      })
      .catch(() => {});
  }, []);

  const lookupTrackingId = async (trackingCode) => {
    const validationErr = validateTrackingId(trackingCode);
    if (validationErr) {
      setActiveShipment(null);
      setError(validationErr);
      return;
    }
    const trimmed = trackingCode.trim();
    setError('');
    setLoading(true);
    try {
      const found = await shipmentService.getByTrackingId(trimmed);
      setActiveShipment(found);
      setSearchId(found.trackingId);
    } catch (err) {
      setActiveShipment(null);
      setError(extractApiError(err, 'Tracking ID not found for your account.'));
    } finally {
      setLoading(false);
    }
  };

  const handleTrackSearch = async (e) => {
    e.preventDefault();
    await lookupTrackingId(searchId);
  };

  const handleUpdated = (updated) => {
    setActiveShipment(updated);
  };

  return (
    <RoleShell
      title="Parcel Tracking Portal"
      subtitle="Enter your Tracking ID to follow your parcel's active carrier and live ETA"
      fullBleed
    >
      <div className="h-full max-w-7xl mx-auto p-4 lg:p-6 flex flex-col gap-4 overflow-y-auto lg:overflow-hidden">
        {/* Tracking ID Lookup Bar */}
        <div className="shrink-0 bg-[#141416] border border-[#27272A] rounded-[12px] p-4 flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2.5">
            <div className="w-8 h-8 rounded-lg bg-[#2A1B05] border border-[#78350F] flex items-center justify-center text-[#FFB500]">
              <Package className="w-4 h-4" />
            </div>
            <div>
              <p className="text-xs font-semibold text-[#FAFAFA]">
                {activeShipment ? `Tracking ${activeShipment.trackingId}` : 'Track Your Parcel'}
              </p>
              <p className="text-[11px] text-[#A1A1AA]">
                {activeShipment
                  ? 'Showing only the active transport carrying your parcel.'
                  : 'Enter a Tracking ID below to view live carrier location and ETA.'}
              </p>
            </div>
          </div>

          <form onSubmit={handleTrackSearch} className="flex items-center gap-2">
            <div className="relative">
              <Search className="w-3.5 h-3.5 text-[#71717A] absolute left-3 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={searchId}
                onChange={(e) => setSearchId(e.target.value)}
                placeholder="Enter Tracking ID (e.g. SR-2026-8841)"
                className="pl-8 pr-7 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg w-64 focus:outline-none focus:border-[#FFB500]"
              />
              {activeShipment && (
                <button
                  type="button"
                  onClick={() => {
                    setActiveShipment(null);
                    setSearchId('');
                    setError('');
                  }}
                  className="absolute right-2 top-1/2 -translate-y-1/2 text-[#71717A] hover:text-[#FAFAFA]"
                  title="Clear tracking view"
                >
                  <X className="w-3.5 h-3.5" />
                </button>
              )}
            </div>
            <button
              type="submit"
              disabled={loading}
              className="px-4 py-2 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold hover:bg-[#E5A200] disabled:opacity-60"
            >
              {loading ? 'Searching...' : 'Track'}
            </button>
          </form>
        </div>

        {error && (
          <div className="shrink-0 p-3 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-xs text-[#FCA5A5]">
            {error}
          </div>
        )}

        {!activeShipment ? (
          <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-10 text-center space-y-4">
            <div className="w-12 h-12 rounded-xl bg-[#2A1B05] border border-[#78350F] flex items-center justify-center text-[#FFB500] mx-auto">
              <Search className="w-5 h-5" />
            </div>
            <div className="max-w-md mx-auto space-y-1">
              <h2 className="text-sm font-semibold text-[#FAFAFA]">
                Enter your Tracking ID to begin live tracking
              </h2>
              <p className="text-xs text-[#A1A1AA]">
                Only the vehicle carrying your shipment will be displayed and followed on the map.
              </p>
            </div>
            {myTrackingIds.length > 0 && (
              <div className="flex flex-wrap items-center justify-center gap-2 pt-2">
                <span className="text-[11px] text-[#71717A]">Your shipments:</span>
                {myTrackingIds.map((tid) => (
                  <button
                    key={tid}
                    type="button"
                    onClick={() => lookupTrackingId(tid)}
                    className="px-2.5 py-1 rounded-md bg-[#0A0A0B] border border-[#27272A] hover:border-[#FFB500] text-xs font-medium text-[#FFB500]"
                  >
                    {tid}
                  </button>
                ))}
              </div>
            )}
          </div>
        ) : (
          <div className="lg:flex-1 lg:min-h-0">
            <LiveParcelTracker
              key={activeShipment.id}
              shipment={activeShipment}
              onUpdated={handleUpdated}
            />
          </div>
        )}
      </div>
    </RoleShell>
  );
}
