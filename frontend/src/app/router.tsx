import { Route, Routes } from 'react-router-dom';
import { ProtectedRoute } from '../auth/ProtectedRoute';
import { LoginPage } from '../features/auth/LoginPage';
import { DashboardPage } from '../features/dashboard/DashboardPage';
import { InventoryPlaceholderPage } from '../features/inventory/InventoryPlaceholderPage';
import { AccessDeniedPage } from '../features/system/AccessDeniedPage';
import { NotFoundPage } from '../features/system/NotFoundPage';
import { AppShell } from '../layouts/AppShell';

export function AppRoutes() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />

      <Route
        element={
          <ProtectedRoute>
            <AppShell />
          </ProtectedRoute>
        }
      >
        <Route path="/" element={<DashboardPage />} />
        <Route path="/forbidden" element={<AccessDeniedPage />} />

        <Route
          path="/inventory/products"
          element={
            <ProtectedRoute requiredPermission="inventory.products.read">
              <InventoryPlaceholderPage
                title="Products"
                description="Manage SKUs, descriptions, categories, and units of measure."
                requiredPermission="inventory.products.read"
                apiEndpoint="GET /api/inventory/products"
              />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/categories"
          element={
            <ProtectedRoute requiredPermission="inventory.categories.read">
              <InventoryPlaceholderPage
                title="Categories"
                description="Organize product hierarchy and category definitions."
                requiredPermission="inventory.categories.read"
                apiEndpoint="GET /api/inventory/categories"
              />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/units"
          element={
            <ProtectedRoute requiredPermission="inventory.units.read">
              <InventoryPlaceholderPage
                title="Units of Measure"
                description="Configure abbreviations and decimal precision rules."
                requiredPermission="inventory.units.read"
                apiEndpoint="GET /api/inventory/units"
              />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/warehouses"
          element={
            <ProtectedRoute requiredPermission="inventory.warehouses.read">
              <InventoryPlaceholderPage
                title="Warehouses"
                description="Manage warehouses and nested storage locations."
                requiredPermission="inventory.warehouses.read"
                apiEndpoint="GET /api/inventory/warehouses"
              />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/stock"
          element={
            <ProtectedRoute requiredPermission="inventory.stock.read">
              <InventoryPlaceholderPage
                title="Stock Overview"
                description="View on-hand stock balances across warehouses and locations."
                requiredPermission="inventory.stock.read"
                apiEndpoint="GET /api/inventory/stock"
              />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/movements"
          element={
            <ProtectedRoute requiredPermission="inventory.stock.read">
              <InventoryPlaceholderPage
                title="Stock Movements"
                description="Inspect the immutable inventory movement ledger."
                requiredPermission="inventory.stock.read"
                apiEndpoint="GET /api/inventory/movements"
              />
            </ProtectedRoute>
          }
        />
      </Route>

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  );
}
