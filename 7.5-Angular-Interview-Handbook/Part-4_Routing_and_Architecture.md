# Part 4 — Routing & Architecture

> **Rapid Fire Angular Interview Handbook — Fullstack Developer (2-3 YOE)**
> Angular 18/19 · Standalone · Signals · Modern Control Flow

---

## Question 31: Angular Router Basics

### 🔹 What
The Angular Router maps URL paths to components. When the URL changes, the router destroys the current component and loads the new one — WITHOUT a full page reload (SPA behavior).

### 🔹 How

```typescript
// app.routes.ts (standalone routing — Angular 19 default)
import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', redirectTo: '/dashboard', pathMatch: 'full' },
  { path: 'dashboard', loadComponent: () =>
      import('./features/dashboard/dashboard.component').then(m => m.DashboardComponent)
  },
  { path: 'users', loadComponent: () =>
      import('./features/users/user-list.component').then(m => m.UserListComponent)
  },
  { path: 'users/:id', loadComponent: () =>
      import('./features/users/user-detail.component').then(m => m.UserDetailComponent)
  },
  { path: '**', loadComponent: () =>
      import('./shared/not-found.component').then(m => m.NotFoundComponent)
  },
];
```

```typescript
// Provide router at bootstrap
bootstrapApplication(AppComponent, {
  providers: [provideRouter(routes)]
});
```

```typescript
// Reading route params in a component
@Component({ ... })
export class UserDetailComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private userService = inject(UserService);

  user = signal<User | null>(null);

  ngOnInit() {
    // params is an Observable — reacts when the param changes (e.g., navigating from /users/1 to /users/2)
    this.route.paramMap.pipe(
      switchMap(params => this.userService.getById(+params.get('id')!))
    ).subscribe(user => this.user.set(user));
  }
}
```

### 🔹 Common Interview Traps

1. **"Route params are static"** — No. `paramMap` is an Observable because the component can stay alive while params change (e.g., navigating between user profiles). If you use `snapshot.paramMap`, you get the value once — it won't update if params change without component re-creation.
2. **"`**` always catches 404s"** — `**` matches any URL not matched by previous routes. Order matters — it MUST be last.

---

## Question 32: Lazy Loading

### 🔹 What
Lazy loading means a route's component (and its dependencies) are loaded **only when the user navigates to that route**. The browser downloads a separate JavaScript chunk on-demand instead of loading everything upfront.

### 🔹 Why
Without lazy loading, a 50-page app downloads ALL component code on initial load. With lazy loading, the initial bundle contains only the shell + router. Each feature loads its own chunk when visited.

### 🔹 How — Standalone Component Lazy Loading

```typescript
// routes — each loadComponent creates a separate chunk
export const routes: Routes = [
  {
    path: 'dashboard',
    loadComponent: () => import('./features/dashboard/dashboard.component')
      .then(m => m.DashboardComponent)
  },
  {
    path: 'orders',
    loadChildren: () => import('./features/orders/orders.routes')
      .then(m => m.orderRoutes)  // Lazy load an entire route tree
  },
];
```

```typescript
// features/orders/orders.routes.ts — sub-routes for the orders feature
export const orderRoutes: Routes = [
  { path: '', component: OrderListComponent },
  { path: 'new', component: OrderFormComponent },
  { path: ':id', component: OrderDetailComponent },
];
```

### 🔹 The Result

```
 Initial load: main.js (500KB)  ← shell, router, shared
 Navigate to /dashboard:         ← dashboard.chunk.js (80KB) loaded on demand
 Navigate to /orders:            ← orders.chunk.js (120KB) loaded on demand
 Navigate to /settings:          ← settings.chunk.js (60KB) loaded on demand
```

### 🔹 Common Interview Traps

1. **"Lazy loading only works with NgModules"** — No. `loadComponent` works with standalone components directly. `loadChildren` works with route files.
2. **"Lazy loaded code is downloaded but not executed until needed"** — No. It's not downloaded at all until the user navigates to that route. The JavaScript chunk only arrives over the network on-demand.

---

## Question 33: Route Guards

### 🔹 What
Guards are functions (or classes) that decide whether navigation should proceed or be blocked. They run BEFORE the route component loads.

### 🔹 How — Modern Functional Guards (Angular 15+)

```typescript
// auth.guard.ts — functional guard (recommended in Angular 18/19)
export const authGuard: CanActivateFn = (route, state) => {
  const auth = inject(AuthState);
  const router = inject(Router);

  if (auth.isAuthenticated()) {
    return true;
  }

  // Redirect to login with return URL
  return router.createUrlTree(['/login'], {
    queryParams: { returnUrl: state.url }
  });
};

// admin.guard.ts — role-based
export const adminGuard: CanActivateFn = () => {
  const auth = inject(AuthState);
  return auth.userRole() === 'admin';
};
```

```typescript
// routes with guards
export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./auth/login.component')... },
  {
    path: 'dashboard',
    canActivate: [authGuard],
    loadComponent: () => import('./features/dashboard/dashboard.component')...
  },
  {
    path: 'admin',
    canActivate: [authGuard, adminGuard], // Both must pass
    loadComponent: () => import('./features/admin/admin.component')...
  },
];
```

### 🔹 Guard Types

| Guard | When It Runs | Use Case |
|-------|-------------|----------|
| **CanActivate** | Before navigating TO a route | Auth check, role check |
| **CanDeactivate** | Before navigating AWAY from a route | "Unsaved changes" confirmation |
| **CanMatch** | Before the route is matched | A/B testing, feature flags |
| **Resolve** | Before component loads, to pre-fetch data | Pre-loading data for a page |

### 🔹 CanDeactivate Example

```typescript
// Prevent leaving with unsaved changes
export const unsavedChangesGuard: CanDeactivateFn<{ hasUnsavedChanges: () => boolean }> =
  (component) => {
    if (component.hasUnsavedChanges()) {
      return confirm('You have unsaved changes. Are you sure you want to leave?');
    }
    return true;
  };

// On the route
{ path: 'orders/:id/edit', canDeactivate: [unsavedChangesGuard], ... }

// Component must implement hasUnsavedChanges()
@Component({ ... })
export class OrderEditComponent {
  isDirty = signal(false);
  hasUnsavedChanges = () => this.isDirty();
}
```

### 🔹 Common Interview Traps

1. **"Guards block the user permanently"** — Guards return `true` (allow), `false` (block), `UrlTree` (redirect), or `Observable<boolean>` (async decision). Always provide an escape route (redirect to login, show message).
2. **"Class-based guards are still recommended"** — Functional guards with `inject()` are the recommended approach in Angular 15+. Class-based guards are deprecated.

---

## Question 34: Resolver

### 🔹 What
A **Resolver** pre-fetches data BEFORE the route component loads. The component receives fully loaded data — no loading spinner needed.

### 🔹 How

```typescript
// user.resolver.ts — functional resolver
export const userResolver: ResolveFn<User> = (route) => {
  const userService = inject(UserService);
  const userId = +route.paramMap.get('id')!;
  return userService.getById(userId);
};
```

```typescript
// Route config
{ path: 'users/:id', resolve: { user: userResolver }, loadComponent: () => ... }
```

```typescript
// Component — data is available immediately
@Component({ ... })
export class UserDetailComponent {
  private route = inject(ActivatedRoute);
  user = toSignal(this.route.data.pipe(map(data => data['user'] as User)));
}
```

### 🔹 When to Use (and Not Use)

**Use:** When you want the page to appear fully loaded — no skeleton/spinner.
**Don't use:** When the API is slow (>500ms). The user sees a blank page with the browser loading indicator. Better to navigate immediately and show a loading state in the component.

### 🔹 Common Interview Traps

1. **"Resolvers solve all data loading"** — They block navigation until data is ready. For slow APIs, this creates a worse UX than showing a loading spinner inside the component.

---

## Question 35: Nested Routes & Layout Components

### 🔹 What
Nested routes render child components within a parent component's `<router-outlet>`. This is how you create layouts (sidebar + content, tabs, etc.).

### 🔹 How

```typescript
// routes
export const routes: Routes = [
  {
    path: '',
    component: MainLayoutComponent, // Shell with sidebar + header
    children: [
      { path: 'dashboard', loadComponent: () => ... },
      { path: 'orders', loadComponent: () => ... },
      { path: 'settings', loadComponent: () => ... },
    ]
  },
  {
    path: 'auth',
    component: AuthLayoutComponent, // Minimal layout (no sidebar)
    children: [
      { path: 'login', loadComponent: () => ... },
      { path: 'register', loadComponent: () => ... },
    ]
  }
];
```

```typescript
// main-layout.component.ts
@Component({
  standalone: true,
  imports: [RouterOutlet, SidebarComponent, HeaderComponent],
  template: `
    <app-header />
    <div class="layout">
      <app-sidebar />
      <main class="content">
        <router-outlet /> <!-- Child route components render here -->
      </main>
    </div>
  `
})
export class MainLayoutComponent {}
```

### 🔹 Common Interview Traps

1. **"router-outlet shows only one component"** — Each `<router-outlet>` shows one component at a time. But you can have NAMED outlets for multiple simultaneous views (advanced, rarely needed).

---

## Question 36: Feature-Based Folder Architecture

### 🔹 What
For scalable Angular apps, organize by **feature, not by type**.

### 🔹 How

```
 ❌ Type-based (doesn't scale):
 src/app/
 ├── components/     (50+ components mixed together)
 ├── services/       (30+ services from different features)
 ├── guards/
 └── pipes/

 ✅ Feature-based (scales):
 src/app/
 ├── core/              # Singleton, app-wide (auth, API, interceptors)
 ├── shared/            # Reusable UI (buttons, tables, pipes)
 └── features/
     ├── dashboard/     # Everything for dashboard
     │   ├── dashboard.component.ts
     │   ├── dashboard.routes.ts
     │   ├── widgets/
     │   └── dashboard.service.ts
     ├── orders/        # Everything for orders
     │   ├── order-list/
     │   ├── order-form/
     │   ├── orders.routes.ts
     │   └── order.service.ts
     └── users/         # Everything for users
```

### 🔹 Why
- **Delete an entire feature** by deleting one folder.
- **Lazy load per feature** — each feature has its own routes file.
- **Team ownership** — one team owns `features/orders/`.
- **Find code fast** — "Where is order logic?" → `features/orders/`.

### 🔹 Common Interview Traps

1. **"Flat structure works for small apps"** — Maybe until 15 components. After that, it becomes unmanageable. Start with feature-based from day one.
