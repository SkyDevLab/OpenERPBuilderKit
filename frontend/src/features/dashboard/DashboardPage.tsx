import { Link } from 'react-router-dom';
import { PermissionGate } from '../../auth/PermissionGate';
import { useAuth } from '../../auth/useAuth';
import { PageHeader } from '../../components/PageHeader';

export function DashboardPage() {
  const { user } = useAuth();

  return (
    <div>
      <PageHeader
        title="Dashboard"
        subtitle={`Signed in as ${user?.displayName ?? 'User'} (${user?.email ?? ''})`}
      />

      <div
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))',
          gap: 16
        }}
      >
        <div className="card">
          <h2 style={{ margin: '0 0 8px', fontSize: 16 }}>Account & Roles</h2>
          <p style={{ margin: '0 0 12px', color: 'var(--color-text-muted)' }}>
            Assigned roles and effective permissions synchronized from Identity.
          </p>
          <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
            {user?.roles.length ? (
              user.roles.map((role) => (
                <span key={role} className="badge">
                  {role}
                </span>
              ))
            ) : (
              <span style={{ color: 'var(--color-text-muted)' }}>No roles assigned</span>
            )}
          </div>
        </div>

        <PermissionGate
          anyOf={[
            'inventory.products.read',
            'inventory.stock.read',
            'inventory.warehouses.read'
          ]}
        >
          <div className="card">
            <h2 style={{ margin: '0 0 8px', fontSize: 16 }}>Inventory Module</h2>
            <p style={{ margin: '0 0 12px', color: 'var(--color-text-muted)' }}>
              Quick access to Inventory navigation placeholders.
            </p>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
              <PermissionGate permission="inventory.products.read">
                <Link to="/inventory/products">Products</Link>
              </PermissionGate>
              <PermissionGate permission="inventory.stock.read">
                <Link to="/inventory/stock">Stock Overview</Link>
              </PermissionGate>
              <PermissionGate permission="inventory.warehouses.read">
                <Link to="/inventory/warehouses">Warehouses</Link>
              </PermissionGate>
            </div>
          </div>
        </PermissionGate>
      </div>
    </div>
  );
}
