import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Plus, Trash2, X, Search, MapPin, AlertTriangle } from 'lucide-react';
import RoleShell from '../../components/layout/RoleShell';
import StatusBadge from '../../components/common/StatusBadge';
import { adminService } from '../../services/adminService';
import { TRANSPORT_MODES } from '../../constants/transportModes';
import {
  extractApiError,
  validateCallsign,
  validateEmail,
  validateFullName,
  validateLicenseNumber
} from '../../utils/validation';

export default function Operators() {
  const navigate = useNavigate();
  const [tab, setTab] = useState('operators');
  const [drivers, setDrivers] = useState([]);
  const [customers, setCustomers] = useState([]);
  const [transports, setTransports] = useState([]);
  const [driverQuery, setDriverQuery] = useState('');
  const [driverRole, setDriverRole] = useState('All');
  const [transportQuery, setTransportQuery] = useState('');
  const [transportMode, setTransportMode] = useState('All');
  const [modalType, setModalType] = useState(null);
  const [error, setError] = useState('');
  const [modalError, setModalError] = useState('');
  const [form, setForm] = useState({});

  const loadTransports = async (q = transportQuery, mode = transportMode) => {
    const t = await adminService.getTransports({ q, mode, limit: 500 });
    setTransports(t);
  };

  const loadAll = async () => {
    const [d, c, t] = await Promise.all([
      adminService.getDrivers(),
      adminService.getCustomers(),
      adminService.getTransports({ q: transportQuery, mode: transportMode, limit: 500 })
    ]);
    setDrivers(d);
    setCustomers(c);
    setTransports(t);
  };

  useEffect(() => {
    loadAll().catch(() => {});
  }, []);

  useEffect(() => {
    if (tab !== 'transports') return undefined;
    const t = setTimeout(() => {
      loadTransports(transportQuery, transportMode).catch(() => {});
    }, 180);
    return () => clearTimeout(t);
  }, [tab, transportQuery, transportMode]);

  const openCreate = (type) => {
    setError('');
    setModalError('');
    if (type === 'operators') {
      setForm({
        fullName: '',
        email: '',
        password: '',
        roleTitle: 'Driver',
        licenseNumber: `CDL-${Math.floor(10000 + Math.random() * 89999)}`,
        experienceYears: 5,
        rating: 4.8,
        status: 'OnDuty'
      });
    } else if (type === 'customers') {
      setForm({ fullName: '', email: '', password: '' });
    } else {
      const dbOperators = drivers.filter((d) => d.isPersistent !== false);
      setForm({
        callsign: `TRK-SR-${Math.floor(100 + Math.random() * 899)}`,
        registrationId: `REG-${Math.floor(1000 + Math.random() * 8999)}`,
        type: 'Truck',
        operatorId: dbOperators[0]?.id || 1,
        currentLat: 40.71,
        currentLng: -74.01,
        speedKmh: 82,
        altitudeMeters: 15,
        status: 'Idle'
      });
    }
    setModalType(type);
  };

  const handleSave = async (e) => {
    e.preventDefault();
    setError('');
    setModalError('');

    let validationErr = '';
    if (modalType === 'operators') {
      validationErr =
        validateFullName(form.fullName) ||
        validateEmail(form.email) ||
        validateLicenseNumber(form.licenseNumber);
    } else if (modalType === 'customers') {
      validationErr = validateFullName(form.fullName) || validateEmail(form.email);
    } else {
      validationErr = validateCallsign(form.callsign, { required: true });
    }
    if (validationErr) {
      setModalError(validationErr);
      return;
    }

    try {
      if (modalType === 'operators') {
        await adminService.createDriver({
          ...form,
          fullName: form.fullName.trim(),
          email: form.email.trim(),
          licenseNumber: form.licenseNumber.trim()
        });
      } else if (modalType === 'customers') {
        await adminService.createCustomer({
          ...form,
          fullName: form.fullName.trim(),
          email: form.email.trim()
        });
      } else {
        await adminService.createTransport({
          ...form,
          callsign: form.callsign.trim().toUpperCase(),
          operatorId: Number(form.operatorId)
        });
      }
      setModalType(null);
      await loadAll();
    } catch (err) {
      setModalError(extractApiError(err, 'Operation failed.'));
    }
  };

  const handleDelete = async (type, id) => {
    setError('');
    try {
      if (type === 'operators') await adminService.deleteDriver(id);
      else if (type === 'customers') await adminService.deleteCustomer(id);
      else await adminService.deleteTransport(id);
      await loadAll();
    } catch (err) {
      setError(err.response?.data?.message || 'Delete failed.');
    }
  };

  return (
    <RoleShell
      title="Fleet, Operators & Customers"
      subtitle="Manage simulated drivers, pilots, captains, transports, and customer accounts"
    >
      <div className="max-w-7xl mx-auto space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-1.5">
            {[
              { id: 'operators', label: `Operators (${drivers.length})` },
              { id: 'transports', label: `Transports (${transports.length})` },
              { id: 'customers', label: `Customers (${customers.length})` }
            ].map((t) => (
              <button
                key={t.id}
                onClick={() => setTab(t.id)}
                className={`px-3.5 py-1.5 rounded-lg text-xs font-medium border ${
                  tab === t.id
                    ? 'bg-[#FFB500] text-[#0A0A0B] border-[#FFB500] font-semibold'
                    : 'bg-[#141416] text-[#A1A1AA] border-[#27272A] hover:text-[#FAFAFA]'
                }`}
              >
                {t.label}
              </button>
            ))}
          </div>

          <button
            onClick={() => openCreate(tab)}
            className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold hover:bg-[#E5A200]"
          >
            <Plus className="w-4 h-4" />
            Add {tab === 'operators' ? 'Operator' : tab === 'transports' ? 'Transport' : 'Customer'}
          </button>
        </div>

        {error && (
          <div className="p-3 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-xs text-[#FCA5A5]">
            {error}
          </div>
        )}

        <div className="bg-[#141416] border border-[#27272A] rounded-[12px] overflow-hidden">
          {tab === 'operators' && (
            <div className="divide-y divide-[#27272A]">
              <div className="p-3 bg-[#141416] flex flex-wrap items-center justify-between gap-2">
                <div className="relative">
                  <Search className="w-3.5 h-3.5 text-[#71717A] absolute left-2.5 top-1/2 -translate-y-1/2" />
                  <input
                    type="text"
                    value={driverQuery}
                    onChange={(e) => setDriverQuery(e.target.value)}
                    placeholder="Search operator, license, callsign..."
                    className="pl-8 pr-3 py-1.5 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg w-72 focus:outline-none focus:border-[#FFB500]"
                  />
                </div>
                <div className="flex flex-wrap items-center gap-1">
                  {['All', 'Driver', 'Pilot', 'Captain'].map((r) => (
                    <button
                      key={r}
                      type="button"
                      onClick={() => setDriverRole(r)}
                      className={`px-2.5 py-1 rounded-md text-xs font-medium border ${
                        driverRole === r
                          ? 'bg-[#FFB500] text-[#0A0A0B] border-[#FFB500] font-semibold'
                          : 'bg-[#0A0A0B] text-[#A1A1AA] border-[#27272A] hover:text-[#FAFAFA]'
                      }`}
                    >
                      {r}
                    </button>
                  ))}
                </div>
              </div>
              <div className="overflow-x-auto">
                <table className="w-full text-left border-collapse">
                  <thead>
                    <tr className="border-b border-[#27272A] bg-[#1C1C20] text-[11px] font-semibold text-[#A1A1AA] uppercase">
                      <th className="py-3 px-4">Operator</th>
                      <th className="py-3 px-4">Role</th>
                      <th className="py-3 px-4">License</th>
                      <th className="py-3 px-4">Assigned Vehicle</th>
                      <th className="py-3 px-4">Experience</th>
                      <th className="py-3 px-4">Safety Rating</th>
                      <th className="py-3 px-4">Status</th>
                      <th className="py-3 px-4 text-right">Actions</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[#27272A] text-xs">
                    {drivers
                      .filter((d) => {
                        if (driverRole !== 'All' && d.roleTitle !== driverRole) return false;
                        const q = driverQuery.trim().toLowerCase();
                        if (!q) return true;
                        return (
                          d.fullName?.toLowerCase().includes(q) ||
                          d.licenseNumber?.toLowerCase().includes(q) ||
                          d.email?.toLowerCase().includes(q) ||
                          d.assignedCallsign?.toLowerCase().includes(q)
                        );
                      })
                      .map((d) => (
                        <tr key={`${d.isPersistent === false ? 'sim' : 'db'}-${d.id}-${d.licenseNumber}`} className="hover:bg-[#1C1C20]">
                          <td className="py-3 px-4 flex items-center gap-2.5">
                            <img
                              src={`https://api.dicebear.com/9.x/avataaars/svg?seed=${encodeURIComponent(d.avatarSeed)}`}
                              alt={d.fullName}
                              className="w-8 h-8 rounded-full bg-[#0A0A0B] border border-[#27272A]"
                            />
                            <div>
                              <p className="font-semibold text-[#FAFAFA]">{d.fullName}</p>
                              <p className="text-[11px] text-[#71717A]">{d.email}</p>
                            </div>
                          </td>
                          <td className="py-3 px-4 text-[#D4D4D8]">{d.roleTitle}</td>
                          <td className="py-3 px-4 text-[#D4D4D8]">{d.licenseNumber}</td>
                          <td className="py-3 px-4">
                            {d.assignedCallsign ? (
                              <span className="text-[#FFB500] font-medium">
                                {d.assignedCallsign}{' '}
                                <span className="text-[#71717A] font-normal">({d.assignedMode})</span>
                              </span>
                            ) : (
                              <span className="text-[#71717A]">Standby</span>
                            )}
                          </td>
                          <td className="py-3 px-4 tabular-nums">{d.experienceYears} yrs</td>
                          <td className="py-3 px-4 tabular-nums font-medium text-[#4ADE80]">
                            {Number(d.rating).toFixed(2)}
                          </td>
                          <td className="py-3 px-4">
                            <StatusBadge status={d.status} />
                          </td>
                          <td className="py-3 px-4 text-right">
                            <div className="inline-flex items-center gap-1">
                              {d.assignedTransportId && (
                                <button
                                  type="button"
                                  onClick={() => navigate(`/admin?focus=${d.assignedTransportId}`)}
                                  className="inline-flex items-center gap-1 px-2 py-1 rounded bg-[#1C1C20] border border-[#27272A] text-[11px] text-[#38BDF8] hover:border-[#38BDF8]"
                                  title="Focus assigned vehicle on map"
                                >
                                  <MapPin className="w-3 h-3" />
                                  Map
                                </button>
                              )}
                              {d.isPersistent !== false && d.id < 10000 && (
                                <button
                                  onClick={() => handleDelete('operators', d.id)}
                                  className="p-1.5 rounded text-[#71717A] hover:text-[#F87171]"
                                  title="Delete DB operator"
                                >
                                  <Trash2 className="w-4 h-4" />
                                </button>
                              )}
                            </div>
                          </td>
                        </tr>
                      ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {tab === 'transports' && (
            <div className="divide-y divide-[#27272A]">
              <div className="p-3 bg-[#141416] flex flex-wrap items-center justify-between gap-2">
                <div className="relative">
                  <Search className="w-3.5 h-3.5 text-[#71717A] absolute left-2.5 top-1/2 -translate-y-1/2" />
                  <input
                    type="text"
                    value={transportQuery}
                    onChange={(e) => setTransportQuery(e.target.value)}
                    placeholder="Search callsign, city, hazard, driver..."
                    className="pl-8 pr-3 py-1.5 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg w-72 focus:outline-none focus:border-[#FFB500]"
                  />
                </div>
                <div className="flex flex-wrap items-center gap-1">
                  {['All', 'Truck', 'Ship', 'Flight', 'Delayed'].map((m) => (
                    <button
                      key={m}
                      type="button"
                      onClick={() => setTransportMode(m)}
                      className={`px-2.5 py-1 rounded-md text-xs font-medium border ${
                        transportMode === m
                          ? 'bg-[#FFB500] text-[#0A0A0B] border-[#FFB500] font-semibold'
                          : 'bg-[#0A0A0B] text-[#A1A1AA] border-[#27272A] hover:text-[#FAFAFA]'
                      }`}
                    >
                      {m}
                    </button>
                  ))}
                </div>
              </div>
              <div className="overflow-x-auto">
                <table className="w-full text-left border-collapse">
                  <thead>
                    <tr className="border-b border-[#27272A] bg-[#1C1C20] text-[11px] font-semibold text-[#A1A1AA] uppercase">
                      <th className="py-3 px-4">Callsign</th>
                      <th className="py-3 px-4">Mode</th>
                      <th className="py-3 px-4">Operator</th>
                      <th className="py-3 px-4">Route & Progress</th>
                      <th className="py-3 px-4">Speed</th>
                      <th className="py-3 px-4">Status / Hazard</th>
                      <th className="py-3 px-4 text-right">Actions</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[#27272A] text-xs">
                    {transports.map((t) => (
                      <tr key={t.id} className="hover:bg-[#1C1C20]">
                        <td className="py-3 px-4">
                          <p className="font-semibold text-[#FFB500]">{t.callsign}</p>
                          <p className="text-[10px] text-[#71717A]">{t.registrationId}</p>
                        </td>
                        <td className="py-3 px-4 text-[#D4D4D8]">{t.type}</td>
                        <td className="py-3 px-4">
                          <p className="text-[#FAFAFA]">{t.operatorName}</p>
                          {t.operatorLicense && (
                            <p className="text-[10px] text-[#71717A]">{t.operatorLicense}</p>
                          )}
                        </td>
                        <td className="py-3 px-4 max-w-[240px]">
                          <p className="text-[#D4D4D8] truncate" title={`${t.originName || ''} → ${t.destinationName || ''}`}>
                            {t.originName || '—'} → {t.destinationName || '—'}
                          </p>
                          <p className="text-[10px] text-[#71717A] tabular-nums">
                            {t.progressPercent ?? 0}% complete · {t.remainingDistanceKm ?? 0} km left
                          </p>
                        </td>
                        <td className="py-3 px-4 tabular-nums">{t.speedKmh} km/h</td>
                        <td className="py-3 px-4">
                          <div className="flex flex-col gap-1 items-start">
                            <StatusBadge status={t.status} />
                            {t.activeHazardType && (
                              <span
                                className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded bg-[#3B0A0A] border border-[#7F1D1D] text-[10px] text-[#FCA5A5]"
                                title={t.activeHazardReason || t.activeHazardType}
                              >
                                <AlertTriangle className="w-2.5 h-2.5" />
                                {t.activeHazardType}
                              </span>
                            )}
                          </div>
                        </td>
                        <td className="py-3 px-4 text-right">
                          <div className="inline-flex items-center gap-1">
                            <button
                              type="button"
                              onClick={() => navigate(`/admin?focus=${t.id}`)}
                              className="inline-flex items-center gap-1 px-2 py-1 rounded bg-[#1C1C20] border border-[#27272A] text-[11px] text-[#38BDF8] hover:border-[#38BDF8]"
                              title="Focus on Live Fleet Map"
                            >
                              <MapPin className="w-3 h-3" />
                              Map
                            </button>
                            {t.isPersistent && (
                              <button
                                onClick={() => handleDelete('transports', t.id)}
                                className="p-1.5 rounded text-[#71717A] hover:text-[#F87171]"
                                title="Delete DB transport"
                              >
                                <Trash2 className="w-4 h-4" />
                              </button>
                            )}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {tab === 'customers' && (
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="border-b border-[#27272A] bg-[#1C1C20] text-[11px] font-semibold text-[#A1A1AA] uppercase">
                  <th className="py-3 px-4">Full Name</th>
                  <th className="py-3 px-4">Email</th>
                  <th className="py-3 px-4">Shipments</th>
                  <th className="py-3 px-4">Joined</th>
                  <th className="py-3 px-4 text-right">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#27272A] text-xs">
                {customers.map((c) => (
                  <tr key={c.id} className="hover:bg-[#1C1C20]">
                    <td className="py-3 px-4 font-semibold text-[#FAFAFA]">{c.fullName}</td>
                    <td className="py-3 px-4 text-[#D4D4D8]">{c.email}</td>
                    <td className="py-3 px-4 tabular-nums">{c.shipmentCount}</td>
                    <td className="py-3 px-4 text-[#A1A1AA]">
                      {new Date(c.createdAt).toLocaleDateString()}
                    </td>
                    <td className="py-3 px-4 text-right">
                      <button
                        onClick={() => handleDelete('customers', c.id)}
                        className="p-1.5 rounded text-[#71717A] hover:text-[#F87171]"
                      >
                        <Trash2 className="w-4 h-4" />
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      </div>

      {/* Create Modal */}
      {modalType && (
        <div className="fixed inset-0 bg-black/70 flex items-center justify-center p-4 z-50">
          <div className="w-full max-w-md bg-[#141416] border border-[#27272A] rounded-[12px] overflow-hidden">
            <div className="px-5 py-4 border-b border-[#27272A] flex items-center justify-between">
              <h2 className="text-sm font-semibold text-[#FAFAFA] capitalize">Add {modalType}</h2>
              <button onClick={() => setModalType(null)} className="text-[#A1A1AA]">
                <X className="w-4 h-4" />
              </button>
            </div>
            <form onSubmit={handleSave} className="p-5 space-y-3">
              {modalError && (
                <div className="p-3 rounded-lg bg-[#3B0A0A] border border-[#7F1D1D] text-xs text-[#FCA5A5]">
                  {modalError}
                </div>
              )}
              {modalType !== 'transports' ? (
                <>
                  <div>
                    <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Full Name</label>
                    <input
                      required
                      value={form.fullName || ''}
                      onChange={(e) => setForm({ ...form, fullName: e.target.value })}
                      className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                    />
                  </div>
                  <div>
                    <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Email</label>
                    <input
                      type="email"
                      required
                      value={form.email || ''}
                      onChange={(e) => setForm({ ...form, email: e.target.value })}
                      className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                    />
                  </div>
                  {modalType === 'operators' && (
                    <div className="grid grid-cols-2 gap-2">
                      <div>
                        <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Role</label>
                        <select
                          value={form.roleTitle}
                          onChange={(e) => setForm({ ...form, roleTitle: e.target.value })}
                          className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                        >
                          <option value="Driver">Driver</option>
                          <option value="Captain">Captain</option>
                          <option value="Pilot">Pilot</option>
                        </select>
                      </div>
                      <div>
                        <label className="block text-xs font-medium text-[#D4D4D8] mb-1">
                          License ID
                        </label>
                        <input
                          required
                          value={form.licenseNumber || ''}
                          onChange={(e) => setForm({ ...form, licenseNumber: e.target.value })}
                          className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                        />
                      </div>
                    </div>
                  )}
                </>
              ) : (
                <>
                  <div className="grid grid-cols-2 gap-2">
                    <div>
                      <label className="block text-xs font-medium text-[#D4D4D8] mb-1">
                        Callsign
                      </label>
                      <input
                        required
                        value={form.callsign || ''}
                        onChange={(e) => setForm({ ...form, callsign: e.target.value })}
                        className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                      />
                    </div>
                    <div>
                      <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Mode</label>
                      <select
                        value={form.type}
                        onChange={(e) => setForm({ ...form, type: e.target.value })}
                        className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                      >
                        {Object.values(TRANSPORT_MODES).map((mode) => (
                          <option key={mode.key} value={mode.key}>
                            {mode.key}
                          </option>
                        ))}
                      </select>
                    </div>
                  </div>
                  <div>
                    <label className="block text-xs font-medium text-[#D4D4D8] mb-1">Operator</label>
                    <select
                      value={form.operatorId}
                      onChange={(e) => setForm({ ...form, operatorId: e.target.value })}
                      className="w-full px-3 py-2 text-xs bg-[#0A0A0B] text-[#FAFAFA] border border-[#27272A] rounded-lg"
                    >
                      {drivers
                        .filter((d) => d.isPersistent !== false && d.id < 10000)
                        .map((d) => (
                          <option key={d.id} value={d.id}>
                            {d.fullName} ({d.roleTitle})
                          </option>
                        ))}
                    </select>
                  </div>
                </>
              )}

              <div className="flex justify-end gap-2 pt-2">
                <button
                  type="button"
                  onClick={() => setModalType(null)}
                  className="px-4 py-2 rounded-lg border border-[#27272A] text-xs font-medium text-[#D4D4D8]"
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  className="px-4 py-2 rounded-lg bg-[#FFB500] text-[#0A0A0B] text-xs font-semibold"
                >
                  Save
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </RoleShell>
  );
}
