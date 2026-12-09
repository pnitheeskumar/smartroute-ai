export default function KpiCard({ label, value, subtext, icon: Icon, tone = 'slate' }) {
  const toneRing =
    tone === 'green'
      ? 'text-[#4ADE80] bg-[#052E16] border-[#14532D]'
      : tone === 'amber'
        ? 'text-[#FFB500] bg-[#2A1B05] border-[#78350F]'
        : tone === 'red'
          ? 'text-[#F87171] bg-[#3B0A0A] border-[#7F1D1D]'
          : tone === 'blue' || tone === 'gold'
            ? 'text-[#FFB500] bg-[#2A1B05] border-[#78350F]'
            : 'text-[#A1A1AA] bg-[#1C1C20] border-[#27272A]';

  return (
    <div className="bg-[#141416] border border-[#27272A] rounded-[12px] p-4 flex items-start justify-between gap-3">
      <div className="min-w-0">
        <p className="text-xs font-medium text-[#A1A1AA] truncate">{label}</p>
        <p className="mt-1 text-2xl font-semibold text-[#FAFAFA] tabular-nums">{value}</p>
        {subtext && <p className="mt-1 text-xs text-[#71717A] truncate">{subtext}</p>}
      </div>
      {Icon && (
        <div className={`w-9 h-9 rounded-lg border flex items-center justify-center shrink-0 ${toneRing}`}>
          <Icon className="w-4 h-4" />
        </div>
      )}
    </div>
  );
}
