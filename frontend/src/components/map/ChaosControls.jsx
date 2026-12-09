import { Play, Pause, RotateCcw, CloudLightning, TrafficCone, X } from 'lucide-react';
import { useSignalR } from '../../context/SignalRContext';
import { trackingService } from '../../services/trackingService';

const SPEEDS = [1, 5, 20, 50];

export default function ChaosControls({ chaosPlacementMode, onSetChaosPlacementMode }) {
  const { simState, setSimState, chaosZones } = useSignalR();

  const toggleRun = async () => {
    const next = simState.isRunning
      ? await trackingService.pauseSimulation()
      : await trackingService.startSimulation();
    setSimState(next);
  };

  const handleReset = async () => {
    const next = await trackingService.resetSimulation();
    setSimState(next);
    onSetChaosPlacementMode(null);
  };

  const handleSpeed = async (mult) => {
    const next = await trackingService.setSpeed(mult);
    setSimState(next);
  };

  return (
    <div className="bg-[#141416] border border-[#27272A] rounded-[12px] px-3 py-2 flex flex-wrap items-center gap-2 shadow-xl">
      {/* Start / Pause / Reset */}
      <div className="flex items-center gap-1 pr-2 border-r border-[#27272A]">
        <button
          onClick={toggleRun}
          className={`inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg text-xs font-semibold border ${
            simState.isRunning
              ? 'bg-[#2A1B05] text-[#FFB500] border-[#78350F]'
              : 'bg-[#052E16] text-[#4ADE80] border-[#14532D]'
          }`}
        >
          {simState.isRunning ? <Pause className="w-3.5 h-3.5" /> : <Play className="w-3.5 h-3.5" />}
          {simState.isRunning ? 'Pause' : 'Start'}
        </button>

        <button
          onClick={handleReset}
          className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg text-xs font-medium bg-[#1C1C20] text-[#E4E4E7] border border-[#27272A] hover:border-[#FFB500]"
          title="Reset simulation & clear chaos zones"
        >
          <RotateCcw className="w-3.5 h-3.5" />
          Reset
        </button>
      </div>

      {/* Time Multiplier */}
      <div className="flex items-center gap-1 pr-2 border-r border-[#27272A]">
        <span className="text-[11px] font-medium text-[#A1A1AA] mr-1">Speed</span>
        {SPEEDS.map((mult) => (
          <button
            key={mult}
            onClick={() => handleSpeed(mult)}
            className={`px-2 py-1 rounded-md text-xs font-semibold tabular-nums border ${
              simState.timeMultiplier === mult
                ? 'bg-[#FFB500] text-[#0A0A0B] border-[#FFB500]'
                : 'bg-[#1C1C20] text-[#A1A1AA] border-[#27272A] hover:text-[#FAFAFA]'
            }`}
          >
            {mult}x
          </button>
        ))}
      </div>

      {/* Chaos Zone Placement */}
      <div className="flex items-center gap-1.5">
        <button
          onClick={() => onSetChaosPlacementMode(chaosPlacementMode === 'Storm' ? null : 'Storm')}
          className={`inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg text-xs font-medium border ${
            chaosPlacementMode === 'Storm'
              ? 'bg-[#EF4444] text-white border-[#EF4444]'
              : 'bg-[#3B0A0A] text-[#F87171] border-[#7F1D1D] hover:border-[#EF4444]'
          }`}
        >
          <CloudLightning className="w-3.5 h-3.5" />
          Drop Storm
        </button>

        <button
          onClick={() =>
            onSetChaosPlacementMode(chaosPlacementMode === 'TrafficJam' ? null : 'TrafficJam')
          }
          className={`inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg text-xs font-medium border ${
            chaosPlacementMode === 'TrafficJam'
              ? 'bg-[#F97316] text-[#0A0A0B] border-[#F97316]'
              : 'bg-[#2E1605] text-[#FB923C] border-[#7C2D12] hover:border-[#F97316]'
          }`}
        >
          <TrafficCone className="w-3.5 h-3.5" />
          Drop Bottleneck
        </button>
      </div>

      {/* Active Hazard Chips */}
      {chaosZones.length > 0 && (
        <div className="flex items-center gap-1 pl-2 border-l border-[#27272A]">
          {chaosZones.map((z) => (
            <span
              key={z.id}
              className="inline-flex items-center gap-1 px-2 py-1 rounded-md text-[11px] font-medium bg-[#3B0A0A] text-[#FCA5A5] border border-[#7F1D1D]"
            >
              {z.type} #{z.id}
              <button
                onClick={() => trackingService.removeChaosZone(z.id)}
                className="hover:text-white"
                aria-label="Remove chaos zone"
              >
                <X className="w-3 h-3" />
              </button>
            </span>
          ))}
        </div>
      )}
    </div>
  );
}
