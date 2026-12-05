export interface NavItem {
  label: string;
  to: string;
  requiredPermission?: string;
}

export interface NavSection {
  title: string;
  items: NavItem[];
}

export const ERP_NAVIGATION: NavSection[] = [
  {
    title: 'Overview',
    items: [{ label: 'Dashboard', to: '/' }]
  },
  {
    title: 'Inventory',
    items: [
      { label: 'Products', to: '/inventory/products', requiredPermission: 'inventory.products.read' },
      { label: 'Categories', to: '/inventory/categories', requiredPermission: 'inventory.categories.read' },
      { label: 'Units', to: '/inventory/units', requiredPermission: 'inventory.units.read' },
      { label: 'Warehouses', to: '/inventory/warehouses', requiredPermission: 'inventory.warehouses.read' },
      { label: 'Stock', to: '/inventory/stock', requiredPermission: 'inventory.stock.read' },
      { label: 'Stock Movements', to: '/inventory/movements', requiredPermission: 'inventory.stock.read' }
    ]
  }
];
