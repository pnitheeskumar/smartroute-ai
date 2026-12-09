import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Plus, X, ArrowRight, MapPin, AlertTriangle, ChevronDown, ChevronUp, Truck } from 'lucide-react';
import RoleShell from '../../components/layout/RoleShell';
import StatusBadge from '../../components/common/StatusBadge';
import { shipmentService } from '../../services/shipmentService';
import { adminService } from '../../services/adminService';
import { trackingService } from '../../services/trackingService';
import { extractApiError, validateTextLength, validateWeightKg } from '../../utils/validation';

const HUB_PRESETS = [
  { name: 'Mumbai Port Hub', lat: 18.949, lng: 72.949 },
  { name: 'Pune Chakan Hub', lat: 18.52, lng: 73.856 },
  { name: 'Port of Rotterdam', lat: 51.924, lng: 4.477 },
  { name: 'Frankfurt Cargo City', lat: 50.11, lng: 8.682 },
  { name: 'Port Newark, NJ', lat: 40.684, lng: -74.151 },
  { name: 'Chicago Logistics Hub', lat: 41.878, lng: -87.629 },
  { name: 'Port of Los Angeles', lat: 33.74, lng: -118.264 },
  { name: 'Dallas Distribution Center', lat: 32.776, lng: -96.797 },
  { name: 'Dubai World Central', lat: 25.253, lng: 55.365 },
  { name: 'Singapore Changi Hub', lat: 1.364, lng: 103.991 }
];

export default function Shipments() {
  const navigate = useNavigate();
  const [shipments, setShipments] = useState([]);
  const [customers, setCustomers] = useState([]);
  const [transports, setTransports] = useState([]);
  const [hubs, setHubs] = useState(HUB_PRESETS);
  const [selectedShipment, setSelectedShipment] = useState(null);
  const [showModal, setShowModal] = useState(false);
  const [filter, setFilter] = useState('All');
  const [error, setError] = useState('');

  const [customerId, setCustomerId] = useState('');
  const [originName, setOriginName] = useState('Mumbai Port Hub');
  const [destinationName, setDestinationName] = useState('Frankfurt Cargo City');
  const [weightKg, setWeightKg] = useState(650);
  const [legs, setLegs] = useState([
    {
      transportId: '',
      originPreset: 0,
      destPreset: 2
    }
  ]);

  const loadAll = async () => {
    const [s, c, t, h] = await Promise.all([
      shipmentService.getAll(),
      adminService.getCustomers(),
      adminService.getTransports({ limit: 500 }),
      trackingService.getHubs().catch(() => HUB_PRESETS)
    ]);
    const hubList = Array.isArray(h) && h.length > 0 ? h : HUB_PRESETS;
    setShipments(s);
    setCustomers(c);
    setTransports(t);
    setHubs(hubList);
    setSelectedShipment((prev) => {
      if (!prev) return s[0] || null;
      return s.find((item) => item.id === prev.id) || s[0] || null;
    });
    if (c.length && !customerId) setCustomerId(String(c[0].id));
    if (t.length) {
      setLegs((prev) =>
        prev.map((l) => (l.transportId ? l : { ...l, transportId: String(t[0].id) }))
      );
    }
  };

  useEffect(() => {
    loadAll().catch(() => {});
    const timer = setInterval(() => {
      loadAll().catch(() => {});
    }, 6000);
    return () => clearInterval(timer);
  }, []);

  const handleLegStatusUpdate = async (shipmentId, legId, nextStatus) => {
    setError('');
    try {
      await shipmentService.updateStatus(shipmentId, {
        legId,
        status: nextStatus,
        reason: nextStatus === 'Delayed' ? 'Admin flagged corridor disruption' : null
      });
      await loadAll();
    } catch (err) {
      setError(err.response?.data?.message || 'Unable to update leg status.');
    }
  };

  const handleCreate = async (e) => {
    e.preventDefault();
    setError('');

    if (!customerId) {
      setError('Please select a customer.');
      return;
    }

    const validationErr =
      validateWeightKg(weightKg) ||
      validateTextLength(originName, 'Origin label', { required: true, min: 2, max: 120 }) ||
      validateTextLength(destinationName, 'Destination label', { required: true, min: 2, max: 120 });
    if (validationErr) {
      setError(validationErr);
      return;
    }

    if (!legs.length) {
      setError('At least one transport leg is required.');
      return;
    }

    for (let i = 0; i < legs.length; i += 1) {
      const l = legs[i];
      if (!l.transportId) {
        setError(`Leg ${i + 1}: please select a transport.`);
        return;
      }
      if (Number(l.originPreset) === Number(l.destPreset)) {
        setError(`Leg ${i + 1}: origin hub and destination hub must be different.`);
        return;
      }
    }

    try {
      const payload = {
        customerId: Number(customerId),
        originName: originName.trim(),
        destinationName: destinationName.trim(),
        weightKg: Number(weightKg),
        legs: legs.map((l) => {
          const orig = hubs[Number(l.originPreset)] || hubs[0];
          const dest = hubs[Number(l.destPreset)] || hubs[1] || hubs[0];
          return {
            transportId: Number(l.transportId),
            originName: orig.name,
            originLat: orig.lat,
            originLng: orig.lng,
            destName: dest.name,
            destLat: dest.lat,
            destLng: dest.lng
          };
        })
      };
      await shipmentService.create(payload);
      setShowModal(false);
      await loadAll();
    } catch (err) {
      setError(extractApiError(err, 'Failed to create shipment.'));
    }
  };

  const visible =
    filter === 'All' ? shipments : shipments.filter((s) => s.status === filter);

  return (
    <RoleShell
      title="Multi-Modal Shipments"
      subtitle="Create, dispatch, and inspect multi-leg truck, ship, and air freight parcels"
    >
      <div className="max-w-7xl mx-auto space-y-4">
        {/* Toolbar */}
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-1.5">
            {['All', 'InTransit', 'Delayed', 'Delivered', 'Pending'].map((st) => (
              <button
                key={st}
                onClick={() => setFilter(st)}
                className={`px-3 py-1.5 rounded-lg text-xs font-medium border ${
                  filter === st
                    ? 'bg-[#FFB500] text-[#0A0A0B] border-[#FFB500] font-semibold'
                    : 'bg-[#141416] text-[#A1A1AA] border-[#27272A] hover:text-[#FAFAFA]'
                }`}
              >
                {st}
              </button>
            ))}
          </div>

          <button
            onClick={() => setShowModal(true)}
            className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold hover:bg-[#E5A200]"
          >
            <Plus className="w-4 h-4" />
            Create Shipment
          </button>
        </div>

        {/* Table */}
        <div className="bg-[#141416] border border-[#27272A] rounded-[12px] overflow-hidden">
          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="border-b border-[#27272A] bg-[#1C1C20] text-[11px] font-semibold text-[#A1A1AA] uppercase tracking-wider">
                  <th className="py-3 px-4">Tracking ID</th>
                  <th className="py-3 px-4">Customer</th>
                  <th className="py-3 px-4">Corridor</th>
                  <th className="py-3 px-4">Multi-Modal Legs</th>
                  <th className="py-3 px-4">ML.NET Risk</th>
                  <th className="py-3 px-4">Status</th>
                  <th className="py-3 px-4">ETA (UTC)</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#27272A] text-xs">
                {visible.map((s) => {
                  const isSelected = selectedShipment?.id === s.id;
                  return (
                    <tr
                      key={s.id}
                      onClick={() => setSelectedShipment(isSelected ? null : s)}
                      className={`cursor-pointer transition-colors ${
                        isSelected ? 'bg-[#1C1C20]' : 'hover:bg-[#1C1C20]'
                      }`}
                    >
                      <td className="py-3 px-4 font-semibold text-[#FFB500]">
                        <div className="flex items-center gap-1.5">
                          <span>{s.trackingId}</span>
                          {isSelected ? (
                            <ChevronUp className="w-3.5 h-3.5 text-[#A1A1AA]" />
                          ) : (
                            <ChevronDown className="w-3.5 h-3.5 text-[#71717A]" />
                          )}
                        </div>
                        <p className="text-[10px] font-normal text-[#71717A] tabular-nums">
                          {s.weightKg} kg cargo
                        </p>
                      </td>
                      <td className="py-3 px-4 text-[#E4E4E7]">
                        <p>{s.customerName}</p>
                        {s.customerAvailability && (
                          <p className="text-[10px] text-[#71717A] truncate max-w-[160px]">
                            {s.customerAvailability}
                          </p>
                        )}
                      </td>
                      <td className="py-3 px-4 text-[#D4D4D8]">
                        <span className="inline-flex items-center gap-1">
                          {s.originName}
                          <ArrowRight className="w-3 h-3 text-[#71717A]" />
                          {s.destinationName}
                        </span>
                      </td>
                      <td className="py-3 px-4">
                        <div className="flex flex-wrap gap-1.5">
                          {s.legs.map((l) => (
                            <span
                              key={l.id}
                              className={`inline-flex items-center gap-1 px-2 py-0.5 rounded border text-[11px] ${
                                l.activeHazardType
                                  ? 'bg-[#3B0A0A] border-[#7F1D1D] text-[#FCA5A5]'
                                  : 'bg-[#0A0A0B] border-[#27272A] text-[#D4D4D8]'
                              }`}
                              title={`${l.originName} → ${l.destName}${l.operatorName ? ` · ${l.operatorName}` : ''}`}
                            >
                              <span className="font-semibold text-[#FAFAFA]">
                                L{l.legOrder}: {l.transportCallsign}
                              </span>
                              <span className="text-[#A1A1AA]">
                                ({l.transportType} · {l.status}
                                {l.currentSpeedKmh ? ` · ${l.currentSpeedKmh} km/h` : ''})
                              </span>
                              {l.activeHazardType && (
                                <span className="font-semibold text-[#F87171]">
                                  · {l.activeHazardType}
                                </span>
                              )}
                            </span>
                          ))}
                        </div>
                      </td>
                      <td className="py-3 px-4 tabular-nums font-medium text-[#FAFAFA]">
                        {s.latestPrediction ? `${s.latestPrediction.delayRiskPercent}%` : '—'}
                      </td>
                      <td className="py-3 px-4">
                        <StatusBadge status={s.status} />
                      </td>
                      <td className="py-3 px-4 text-[#A1A1AA] tabular-nums">
                        {new Date(s.estimatedDeliveryUtc).toLocaleString([], {
                          month: 'short',
                          day: 'numeric',
                          hour: '2-digit',
                          minute: '2-digit'
                        })}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>

        {/* Selected Shipment Full Multi-Modal Transport Details */}
        {selectedShipment && (
          <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-5 space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[#27272A] pb-3">
              <div>
                <div className="flex items-center gap-2">
                  <span className="text-sm font-semibold text-[#FFB500]">
                    {selectedShipment.trackingId}
                  </span>
                  <StatusBadge status={selectedShipment.status} />
                  <span className="text-xs text-[#A1A1AA]">
                    · {selectedShipment.customerName} ({selectedShipment.customerEmail})
                  </span>
                </div>
                <p className="text-xs text-[#D4D4D8] mt-1">
                  {selectedShipment.originName} → {selectedShipment.destinationName} ·{' '}
                  {selectedShipment.weightKg} kg
                  {selectedShipment.customerAvailability
                    ? ` · Window: ${selectedShipment.customerAvailability}`
                    : ''}
                </p>
              </div>
              {selectedShipment.latestPrediction && (
                <div className="text-right text-xs">
                  <p className="font-semibold text-[#FAFAFA]">
                    ML.NET Risk: {selectedShipment.latestPrediction.delayRiskPercent}% (
                    {selectedShipment.latestPrediction.predictedStatus})
                  </p>
                  {selectedShipment.latestPrediction.reasons?.length > 0 && (
                    <p className="text-[11px] text-[#A1A1AA]">
                      {selectedShipment.latestPrediction.reasons[0]}
                    </p>
                  )}
                </div>
              )}
            </div>

            <div className="grid md:grid-cols-2 lg:grid-cols-3 gap-3">
              {selectedShipment.legs.map((leg) => (
                <div
                  key={leg.id}
                  className="bg-[#0A0A0B] border border-[#27272A] rounded-xl p-3.5 space-y-2.5 text-xs"
                >
                  <div className="flex items-center justify-between gap-2">
                    <div className="flex items-center gap-1.5 font-semibold text-[#FAFAFA]">
                      <Truck className="w-3.5 h-3.5 text-[#FFB500]" />
                      <span>
                        Leg {leg.legOrder} · {leg.transportCallsign}
                      </span>
                    </div>
                    <StatusBadge status={leg.status} />
                  </div>

                  <div className="text-[11px] text-[#D4D4D8]">
                    <p className="font-medium text-[#FAFAFA]">
                      {leg.originName} → {leg.destName}
                    </p>
                    <p className="text-[#A1A1AA] mt-0.5">
                      Mode: {leg.transportType} · Speed: {leg.currentSpeedKmh ?? '—'} km/h ·{' '}
                      {leg.progressPercent != null ? `${leg.progressPercent}%` : '—'}
                    </p>
                    <p className="text-[#A1A1AA] mt-0.5">
                      Operator: {leg.operatorName || 'Unassigned'}
                      {leg.operatorLicense ? ` (${leg.operatorLicense})` : ''}
                    </p>
                  </div>

                  {leg.activeHazardType && (
                    <div className="p-2 rounded bg-[#3B0A0A] border border-[#7F1D1D] text-[11px] text-[#FCA5A5] flex items-start gap-1.5">
                      <AlertTriangle className="w-3.5 h-3.5 shrink-0 mt-0.5" />
                      <span>
                        <strong>{leg.activeHazardType}:</strong> {leg.activeHazardReason}
                      </span>
                    </div>
                  )}

                  <div className="flex flex-wrap items-center gap-1.5 pt-1 border-t border-[#27272A]">
                    <button
                      type="button"
                      onClick={() => navigate(`/admin?focus=${leg.transportId}`)}
                      className="inline-flex items-center gap-1 px-2.5 py-1 rounded bg-[#1C1C20] border border-[#27272A] text-[11px] font-medium text-[#38BDF8] hover:border-[#38BDF8]"
                    >
                      <MapPin className="w-3 h-3" />
                      Track Live
                    </button>
                    {leg.status !== 'Completed' && (
                      <>
                        <button
                          type="button"
                          onClick={() => handleLegStatusUpdate(selectedShipment.id, leg.id, 'EnRoute')}
                          className="px-2 py-1 rounded bg-[#1C1C20] border border-[#27272A] text-[11px] text-[#E4E4E7] hover:border-[#FFB500]"
                        >
                          EnRoute
                        </button>
                        <button
                          type="button"
                          onClick={() => handleLegStatusUpdate(selectedShipment.id, leg.id, 'Completed')}
                          className="px-2 py-1 rounded bg-[#052E16] border border-[#14532D] text-[11px] text-[#4ADE80]"
                        >
                          Arrived
                        </button>
                      </>
                    )}
                  </div>
                </div>
              ))}
            </div>
          </div>
        )}
      </div>

      {/* Create Modal */}
      {showModal && (
        <div className="fixed inset-0 bg-black/70 flex items-center justify-center p-4 z-50">
          <div className="w-full max-w-2xl bg-[#141416] border border-[#27272A] rounded-[12px] overflow-hidden">
            <div className="px-5 py-4 border-b border-[#27272A] flex items-center justify-between">
              <h2 className="text-sm font-semibold text-[#FAFAFA]">Dispatch Multi-Modal Shipment</h2>
              <button onClick={() => setShowModal(false)} className="text-[#A1A1AA] hover:text-[#FAFAFA]">
                <X className="w-4 h-4" />
              </button>
            </div>

            <form onSubmit={handleCreate} className="p-5 space-y-4 max-h-[80vh] overflow-y-auto">
              {error && (
                <div className="p-3 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-xs text-[#FCA5A5]">
                  {error}
                </div>
              )}

              <div className="grid sm:grid-cols-2 gap-3">
                <div>
                  <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Customer</label>
                  <select
                    value={customerId}
                    onChange={(e) => setCustomerId(e.target.value)}
                    className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                  >
                    {customers.map((c) => (
                      <option key={c.id} value={c.id}>
                        {c.fullName} ({c.email})
                      </option>
                    ))}
                  </select>
                </div>

                <div>
                  <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Weight (kg)</label>
                  <input
                    type="number"
                    step="0.1"
                    min="0.1"
                    max="500000"
                    required
                    value={weightKg}
                    onChange={(e) => setWeightKg(e.target.value)}
                    className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                  />
                </div>

                <div>
                  <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Origin Label</label>
                  <input
                    type="text"
                    required
                    value={originName}
                    onChange={(e) => setOriginName(e.target.value)}
                    className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                  />
                </div>

                <div>
                  <label className="block text-xs font-medium text-[#D4D4D8] mb-1">
                    Destination Label
                  </label>
                  <input
                    type="text"
                    required
                    value={destinationName}
                    onChange={(e) => setDestinationName(e.target.value)}
                    className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                  />
                </div>
              </div>

              <div className="space-y-2">
                <div className="flex items-center justify-between">
                  <span className="text-xs font-semibold text-[#FAFAFA]">Transport Legs</span>
                  <button
                    type="button"
                    onClick={() =>
                      setLegs((prev) => [
                        ...prev,
                        {
                          transportId: transports[0]?.id ? String(transports[0].id) : '',
                          originPreset: 2,
                          destPreset: 3
                        }
                      ])
                    }
                    className="text-xs font-medium text-[#FFB500] hover:underline"
                  >
                    + Add Leg
                  </button>
                </div>

                {legs.map((leg, idx) => (
                  <div
                    key={idx}
                    className="grid sm:grid-cols-3 gap-2 p-3 rounded-lg bg-[#0A0A0B] border border-[#27272A]"
                  >
                    <div>
                      <label className="block text-[11px] text-[#A1A1AA] mb-1">
                        Leg {idx + 1} Transport
                      </label>
                      <select
                        value={leg.transportId}
                        onChange={(e) =>
                          setLegs((prev) =>
                            prev.map((item, i) =>
                              i === idx ? { ...item, transportId: e.target.value } : item
                            )
                          )
                        }
                        className="w-full px-2 py-1.5 text-xs bg-[#141416] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                      >
                        {transports.map((t) => (
                          <option key={t.id} value={t.id}>
                            {t.callsign} ({t.type}) · {t.operatorName}
                            {t.originName ? ` · ${t.originName.split(',')[0]}` : ''}
                          </option>
                        ))}
                      </select>
                    </div>

                    <div>
                      <label className="block text-[11px] text-[#A1A1AA] mb-1">
                        From Hub ({hubs.length} cities)
                      </label>
                      <select
                        value={leg.originPreset}
                        onChange={(e) =>
                          setLegs((prev) =>
                            prev.map((item, i) =>
                              i === idx ? { ...item, originPreset: Number(e.target.value) } : item
                            )
                          )
                        }
                        className="w-full px-2 py-1.5 text-xs bg-[#141416] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                      >
                        {hubs.map((h, hIdx) => (
                          <option key={`sh-o-${h.name}`} value={hIdx}>
                            {h.name}
                          </option>
                        ))}
                      </select>
                    </div>

                    <div>
                      <label className="block text-[11px] text-[#A1A1AA] mb-1">
                        To Hub ({hubs.length} cities)
                      </label>
                      <select
                        value={leg.destPreset}
                        onChange={(e) =>
                          setLegs((prev) =>
                            prev.map((item, i) =>
                              i === idx ? { ...item, destPreset: Number(e.target.value) } : item
                            )
                          )
                        }
                        className="w-full px-2 py-1.5 text-xs bg-[#141416] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                      >
                        {hubs.map((h, hIdx) => (
                          <option key={`sh-d-${h.name}`} value={hIdx}>
                            {h.name}
                          </option>
                        ))}
                      </select>
                    </div>
                  </div>
                ))}
              </div>

              <div className="flex justify-end gap-2 pt-2">
                <button
                  type="button"
                  onClick={() => setShowModal(false)}
                  className="px-4 py-2 rounded-lg border border-[#27272A] text-xs font-medium text-[#D4D4D8]"
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  className="px-4 py-2 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold hover:bg-[#E5A200]"
                >
                  Create & Dispatch
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </RoleShell>
  );
}
