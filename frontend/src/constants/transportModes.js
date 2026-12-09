export const TRANSPORT_MODES = {
  Truck: {
    key: 'Truck',
    label: 'Heavy Truck',
    shortLabel: 'Trucks',
    routeColor: '#38BDF8',
    accentColor: '#FFB500',
    chaseZoom: 12.8,
    focusZoom: 12.2,
    chasePitch: 50
  },
  Ship: {
    key: 'Ship',
    label: 'Cargo Vessel',
    shortLabel: 'Ships',
    routeColor: '#2DD4BF',
    accentColor: '#2DD4BF',
    chaseZoom: 8.5,
    focusZoom: 8.5,
    chasePitch: 48
  },
  Flight: {
    key: 'Flight',
    label: 'Cargo Aircraft',
    shortLabel: 'Flights',
    routeColor: '#A78BFA',
    accentColor: '#A78BFA',
    chaseZoom: 7.5,
    focusZoom: 7.5,
    chasePitch: 48
  },
  Rail: {
    key: 'Rail',
    label: 'Freight Rail',
    shortLabel: 'Rail',
    routeColor: '#F59E0B',
    accentColor: '#F59E0B',
    chaseZoom: 11.2,
    focusZoom: 11.0,
    chasePitch: 48
  },
  CargoDrone: {
    key: 'CargoDrone',
    label: 'Cargo Drone',
    shortLabel: 'Drones',
    routeColor: '#EC4899',
    accentColor: '#EC4899',
    chaseZoom: 13.5,
    focusZoom: 13.0,
    chasePitch: 52
  }
};

export function resolveTransportMode(type) {
  return TRANSPORT_MODES[type] || {
    key: type || 'Custom',
    label: type || 'Custom Carrier',
    shortLabel: `${type || 'Custom'}`,
    routeColor: '#38BDF8',
    accentColor: '#FFB500',
    chaseZoom: 11.0,
    focusZoom: 10.5,
    chasePitch: 48
  };
}

export const MODE_ROUTE_COLOR_MATCH_EXPRESSION = [
  'match',
  ['get', 'type'],
  ...Object.values(TRANSPORT_MODES).flatMap((m) => [m.key, m.routeColor]),
  '#38BDF8'
];
