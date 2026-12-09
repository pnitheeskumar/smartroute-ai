import { BrainCircuit, Clock, AlertTriangle, CheckCircle2 } from 'lucide-react';
import StatusBadge from './StatusBadge';

export default function DelayRiskCard({ prediction, compact = false }) {
  if (!prediction) {
    return (
      <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 text-xs text-[#A1A1AA]">
        No ML.NET prediction computed yet for this transport.
      </div>
    );
  }

  const risk = Number(prediction.delayRiskPercent || 0);
  const barColor =
    risk >= 65 ? 'bg-[#EF4444]' : risk >= 35 ? 'bg-[#F97316]' : 'bg-[#22C55E]';

  return (
    <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 space-y-3">
      <div className="flex items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <BrainCircuit className="w-4 h-4 text-[#FFB500]" />
          <span className="text-xs font-semibold text-[#FAFAFA]">ML.NET Delay Risk</span>
        </div>
        <StatusBadge status={prediction.predictedStatus} />
      </div>

      <div>
        <div className="flex items-baseline justify-between mb-1.5">
          <span className="text-2xl font-semibold text-[#FAFAFA] tabular-nums">{risk.toFixed(1)}%</span>
          {prediction.updatedEtaUtc && (
            <span className="inline-flex items-center gap-1 text-xs text-[#A1A1AA]">
              <Clock className="w-3.5 h-3.5 text-[#FFB500]" />
              ETA{' '}
              {new Date(prediction.updatedEtaUtc).toLocaleString([], {
                month: 'short',
                day: 'numeric',
                hour: '2-digit',
                minute: '2-digit'
              })}
            </span>
          )}
        </div>
        <div className="w-full h-2 bg-[#1C1C20] rounded-full overflow-hidden">
          <div
            className={`h-full transition-all duration-300 ${barColor}`}
            style={{ width: `${Math.min(100, Math.max(2, risk))}%` }}
          />
        </div>
      </div>

      {!compact && prediction.reasons?.length > 0 && (
        <div className="space-y-1.5 pt-2 border-t border-[#27272A]">
          <p className="text-[11px] font-semibold text-[#A1A1AA]">Top Risk Factors</p>
          <ul className="space-y-1">
            {prediction.reasons.map((reason, idx) => (
              <li key={idx} className="flex items-start gap-1.5 text-xs text-[#E4E4E7]">
                <AlertTriangle className="w-3.5 h-3.5 text-[#F97316] shrink-0 mt-0.5" />
                <span>{reason}</span>
              </li>
            ))}
          </ul>
        </div>
      )}

      {!compact && prediction.recommendedActions?.length > 0 && (
        <div className="space-y-1.5 pt-2 border-t border-[#27272A]">
          <p className="text-[11px] font-semibold text-[#A1A1AA]">Recommended Actions</p>
          <ul className="space-y-1">
            {prediction.recommendedActions.map((act, idx) => (
              <li key={idx} className="flex items-start gap-1.5 text-xs text-[#E4E4E7]">
                <CheckCircle2 className="w-3.5 h-3.5 text-[#4ADE80] shrink-0 mt-0.5" />
                <span>{act}</span>
              </li>
            ))}
          </ul>
        </div>
      )}
    </div>
  );
}
