const STATUS_STYLES = {
  Delivered: 'bg-[#052E16] text-[#4ADE80] border-[#14532D]',
  OnTime: 'bg-[#052E16] text-[#4ADE80] border-[#14532D]',
  Completed: 'bg-[#052E16] text-[#4ADE80] border-[#14532D]',
  Arrived: 'bg-[#052E16] text-[#4ADE80] border-[#14532D]',
  OnDuty: 'bg-[#052E16] text-[#4ADE80] border-[#14532D]',

  InTransit: 'bg-[#2A1B05] text-[#FFB500] border-[#78350F]',
  EnRoute: 'bg-[#2A1B05] text-[#FFB500] border-[#78350F]',
  AtRisk: 'bg-[#2E1605] text-[#FB923C] border-[#7C2D12]',
  Rerouting: 'bg-[#2E1605] text-[#FB923C] border-[#7C2D12]',
  Loading: 'bg-[#2A1B05] text-[#FFB500] border-[#78350F]',

  Delayed: 'bg-[#3B0A0A] text-[#F87171] border-[#7F1D1D]',
  HighRisk: 'bg-[#3B0A0A] text-[#F87171] border-[#7F1D1D]',

  Pending: 'bg-[#1C1C20] text-[#A1A1AA] border-[#27272A]',
  Idle: 'bg-[#1C1C20] text-[#A1A1AA] border-[#27272A]',
  OffDuty: 'bg-[#1C1C20] text-[#A1A1AA] border-[#27272A]'
};

export default function StatusBadge({ status }) {
  const style = STATUS_STYLES[status] || STATUS_STYLES.Pending;
  return (
    <span
      className={`inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-medium border ${style}`}
    >
      {status}
    </span>
  );
}
