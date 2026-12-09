import { ArrowRight } from 'lucide-react';

export default function RouteEndpointsCard({
  originName,
  destinationName,
  bgClass = 'bg-[#0A0A0B]'
}) {
  const origin = originName || 'Origin Hub';
  const dest = destinationName || 'Destination Hub';

  return (
    <div
      data-testid="route-endpoints-card"
      className={`group relative grid grid-cols-[1fr_auto_1fr] items-center gap-2 ${bgClass} border border-[#27272A] rounded-lg p-2.5 text-xs hover:border-[#52525B] transition-colors`}
    >
      <div className="min-w-0" title={origin}>
        <p className="text-[10px] uppercase tracking-wider text-[#71717A]">From</p>
        <p className="font-semibold text-[#FAFAFA] truncate mt-0.5">{origin}</p>
      </div>
      <ArrowRight className="w-3.5 h-3.5 text-[#FFB500] shrink-0" />
      <div className="min-w-0 text-right" title={dest}>
        <p className="text-[10px] uppercase tracking-wider text-[#71717A]">To</p>
        <p className="font-semibold text-[#FFB500] truncate mt-0.5">{dest}</p>
      </div>

      {/* Hover Tooltip Showing Complete Untruncated Origin -> Destination */}
      <div className="pointer-events-none hidden group-hover:block absolute left-0 right-0 top-full mt-1.5 z-40 bg-[#09090B] border border-[#FFB500]/70 rounded-lg p-2.5 shadow-2xl text-[11px] leading-relaxed">
        <div className="flex items-start justify-between gap-2">
          <div>
            <span className="text-[#71717A] uppercase text-[9px] block">Full Origin</span>
            <span className="text-[#FAFAFA] font-medium break-words">{origin}</span>
          </div>
          <ArrowRight className="w-3 h-3 text-[#FFB500] shrink-0 mt-3" />
          <div className="text-right">
            <span className="text-[#71717A] uppercase text-[9px] block">Full Destination</span>
            <span className="text-[#FFB500] font-medium break-words">{dest}</span>
          </div>
        </div>
      </div>
    </div>
  );
}
