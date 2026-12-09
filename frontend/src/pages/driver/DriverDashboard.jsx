import { useEffect, useState } from 'react';
import RoleShell from '../../components/layout/RoleShell';
import RouteOptimizerMap from './RouteOptimizerMap';
import { shipmentService } from '../../services/shipmentService';

export default function DriverDashboard() {
  const [shipments, setShipments] = useState([]);
  const [selected, setSelected] = useState(null);

  const loadShipments = async () => {
    const data = await shipmentService.getAll();
    setShipments(data);
    if (data.length && !selected) {
      setSelected(data[0]);
    } else if (selected) {
      const updated = data.find((s) => s.id === selected.id);
      if (updated) setSelected(updated);
    }
  };

  useEffect(() => {
    loadShipments().catch(() => {});
  }, []);

  const handleStatusAction = async (shipmentId, legId, status, reason = null) => {
    const resolvedReason =
      reason || (status === 'Delayed' ? 'Driver reported corridor congestion' : null);
    const updated = await shipmentService.updateStatus(shipmentId, {
      legId,
      status,
      reason: resolvedReason
    });
    setShipments((prev) => prev.map((s) => (s.id === shipmentId ? updated : s)));
    setSelected(updated);
  };

  return (
    <RoleShell
      title="Driver Dispatch & Route Manifest"
      subtitle="Assigned parcel queue · 2-Opt TSP stop sequencing · OSRM road corridors"
    >
      <div className="h-[calc(100vh-8.5rem)]">
        <RouteOptimizerMap
          shipments={shipments}
          selectedShipment={selected}
          onSelectShipment={setSelected}
          onStatusAction={handleStatusAction}
        />
      </div>
    </RoleShell>
  );
}
