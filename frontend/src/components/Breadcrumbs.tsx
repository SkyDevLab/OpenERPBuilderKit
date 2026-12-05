import { Link, useLocation } from 'react-router-dom';

const LABEL_MAP: Record<string, string> = {
  inventory: 'Inventory',
  products: 'Products',
  categories: 'Categories',
  units: 'Units of Measure',
  warehouses: 'Warehouses',
  stock: 'Stock Overview',
  movements: 'Stock Movements',
  forbidden: 'Access Denied'
};

export function Breadcrumbs() {
  const { pathname } = useLocation();
  const segments = pathname.split('/').filter(Boolean);

  if (segments.length === 0) {
    return (
      <nav aria-label="Breadcrumb" style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
        <span>Dashboard</span>
      </nav>
    );
  }

  return (
    <nav aria-label="Breadcrumb" style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
      <Link to="/">Dashboard</Link>
      {segments.map((seg, index) => {
        const path = '/' + segments.slice(0, index + 1).join('/');
        const label = LABEL_MAP[seg] ?? seg;
        const isLast = index === segments.length - 1;
        return (
          <span key={path}>
            {' / '}
            {isLast ? <span style={{ color: 'var(--color-text)', fontWeight: 500 }}>{label}</span> : <Link to={path}>{label}</Link>}
          </span>
        );
      })}
    </nav>
  );
}
