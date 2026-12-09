import RoleShell from '../../components/layout/RoleShell';
import FleetMap from './FleetMap';

export default function AdminDashboard() {
  return (
    <RoleShell
      title="Global Fleet Command Center"
      subtitle="Live multi-agent simulation · WebGL2 3D Globe · ML.NET risk telemetry"
      fullBleed={true}
    >
      <FleetMap />
    </RoleShell>
  );
}
