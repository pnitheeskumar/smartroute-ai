import { useEffect, useState } from 'react';
import {
  ResponsiveContainer,
  BarChart,
  Bar,
  XAxis,
  YAxis,
  CartesianGrid,
  Tooltip,
  PieChart,
  Pie,
  Cell
} from 'recharts';
import { Truck, Package, AlertTriangle, CheckCircle2 } from 'lucide-react';
import RoleShell from '../../components/layout/RoleShell';
import KpiCard from '../../components/common/KpiCard';
import { adminService } from '../../services/adminService';

const RISK_COLORS = ['#22C55E', '#FFB500', '#EF4444'];
const TOOLTIP_STYLE = {
  backgroundColor: '#141416',
  border: '1px solid #27272A',
  borderRadius: '8px',
  color: '#FAFAFA',
  fontSize: '12px'
};

export default function Analytics() {
  const [kpis, setKpis] = useState(null);
  const [analytics, setAnalytics] = useState(null);

  useEffect(() => {
    Promise.all([adminService.getKpis(), adminService.getAnalytics()])
      .then(([k, a]) => {
        setKpis(k);
        setAnalytics(a);
      })
      .catch(() => {});
  }, []);

  return (
    <RoleShell
      title="Fleet & ML.NET Analytics"
      subtitle="Multi-modal throughput, delay risk distribution, and corridor velocity metrics"
    >
      <div className="max-w-7xl mx-auto space-y-6">
        {kpis && (
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
            <KpiCard
              label="Active Fleet Units"
              value={kpis.activeTransports}
              subtext={`${kpis.trucksCount} Trucks · ${kpis.shipsCount} Ships · ${kpis.flightsCount} Flights`}
              icon={Truck}
              tone="gold"
            />
            <KpiCard
              label="Total Shipments"
              value={kpis.totalShipments}
              subtext={`${kpis.inTransitShipments} In Transit · ${kpis.deliveredShipments} Delivered`}
              icon={Package}
              tone="slate"
            />
            <KpiCard
              label="On-Time Performance"
              value={`${kpis.onTimeRatePercent}%`}
              subtext="Across active multi-modal legs"
              icon={CheckCircle2}
              tone="green"
            />
            <KpiCard
              label="Average ML.NET Risk"
              value={`${kpis.averageDelayRiskPercent}%`}
              subtext={`${kpis.activeChaosZones} active hazard zone(s)`}
              icon={AlertTriangle}
              tone={kpis.averageDelayRiskPercent >= 50 ? 'red' : 'amber'}
            />
          </div>
        )}

        {analytics && (
          <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
            {/* Mode Speed & Count */}
            <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-5">
              <h2 className="text-sm font-semibold text-[#FAFAFA] mb-4">
                Fleet Count & Average Speed by Mode (km/h)
              </h2>
              <div className="h-64">
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart data={analytics.byMode}>
                    <CartesianGrid strokeDasharray="3 3" stroke="#27272A" />
                    <XAxis dataKey="mode" tick={{ fontSize: 12, fill: '#A1A1AA' }} />
                    <YAxis tick={{ fontSize: 12, fill: '#A1A1AA' }} />
                    <Tooltip contentStyle={TOOLTIP_STYLE} />
                    <Bar dataKey="avgSpeedKmh" name="Avg Speed (km/h)" fill="#FFB500" radius={[6, 6, 0, 0]} />
                    <Bar dataKey="count" name="Units" fill="#F97316" radius={[6, 6, 0, 0]} />
                  </BarChart>
                </ResponsiveContainer>
              </div>
            </div>

            {/* ML.NET Delay Risk Bands */}
            <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-5">
              <h2 className="text-sm font-semibold text-[#FAFAFA] mb-2">
                ML.NET Delay Risk Distribution
              </h2>
              <div className="h-56 flex items-center justify-center">
                <ResponsiveContainer width="100%" height="100%">
                  <PieChart>
                    <Pie
                      data={analytics.riskBuckets.filter((b) => b.count > 0)}
                      dataKey="count"
                      nameKey="band"
                      cx="50%"
                      cy="50%"
                      outerRadius={82}
                      isAnimationActive={false}
                      label={({ band, count }) => `${count}`}
                    >
                      {analytics.riskBuckets
                        .filter((b) => b.count > 0)
                        .map((entry) => {
                          const origIdx = analytics.riskBuckets.findIndex((b) => b.band === entry.band);
                          return <Cell key={entry.band} fill={RISK_COLORS[origIdx % RISK_COLORS.length]} />;
                        })}
                    </Pie>
                    <Tooltip contentStyle={TOOLTIP_STYLE} />
                  </PieChart>
                </ResponsiveContainer>
              </div>
              <div className="flex flex-wrap items-center justify-center gap-3 pt-1 text-[11px] text-[#A1A1AA]">
                {analytics.riskBuckets.map((b, idx) => (
                  <span key={b.band} className="inline-flex items-center gap-1.5">
                    <span
                      className="w-2.5 h-2.5 rounded-full inline-block"
                      style={{ backgroundColor: RISK_COLORS[idx % RISK_COLORS.length] }}
                    />
                    <span>
                      {b.band}: <strong className="text-[#FAFAFA] tabular-nums">{b.count}</strong>
                    </span>
                  </span>
                ))}
              </div>
            </div>

            {/* Shipments by Status */}
            <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-5">
              <h2 className="text-sm font-semibold text-[#FAFAFA] mb-4">Shipments by Status</h2>
              <div className="h-64">
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart data={analytics.byStatus}>
                    <CartesianGrid strokeDasharray="3 3" stroke="#27272A" />
                    <XAxis dataKey="status" tick={{ fontSize: 12, fill: '#A1A1AA' }} />
                    <YAxis allowDecimals={false} tick={{ fontSize: 12, fill: '#A1A1AA' }} />
                    <Tooltip contentStyle={TOOLTIP_STYLE} />
                    <Bar dataKey="count" fill="#22C55E" radius={[6, 6, 0, 0]} />
                  </BarChart>
                </ResponsiveContainer>
              </div>
            </div>

            {/* Corridor Payload */}
            <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-5">
              <h2 className="text-sm font-semibold text-[#FAFAFA] mb-4">
                Active Shipment Payloads (kg)
              </h2>
              <div className="h-64">
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart data={analytics.corridorThroughput}>
                    <CartesianGrid strokeDasharray="3 3" stroke="#27272A" />
                    <XAxis dataKey="trackingId" tick={{ fontSize: 11, fill: '#A1A1AA' }} />
                    <YAxis tick={{ fontSize: 12, fill: '#A1A1AA' }} />
                    <Tooltip contentStyle={TOOLTIP_STYLE} />
                    <Bar dataKey="weightKg" name="Weight (kg)" fill="#F97316" radius={[6, 6, 0, 0]} />
                  </BarChart>
                </ResponsiveContainer>
              </div>
            </div>
          </div>
        )}
      </div>
    </RoleShell>
  );
}
