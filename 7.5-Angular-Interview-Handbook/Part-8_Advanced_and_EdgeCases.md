# Part 8 — Advanced & Edge Cases

> **Rapid Fire Angular Interview Handbook — Fullstack Developer (2-3 YOE)**
> Angular 18/19 · Standalone · Signals · Modern Control Flow

---

## Question 56: Dynamic Component Loading

### 🔹 What
Loading components at runtime based on data — useful for plugin architectures, dashboards with configurable widgets, or rendering different components based on API configuration.

### 🔹 How — Modern Approach (Angular 17+)

```typescript
@Component({
  standalone: true,
  imports: [NgComponentOutlet],
  template: `
    @for (widget of dashboardConfig(); track widget.id) {
      <ng-container [ngComponentOutlet]="resolveWidget(widget.type)" />
    }
  `
})
export class DashboardComponent {
  dashboardConfig = signal<WidgetConfig[]>([]);

  private widgetMap = new Map<string, Type<any>>([
    ['sales-chart', SalesChartComponent],
    ['recent-orders', RecentOrdersComponent],
    ['user-stats', UserStatsComponent],
  ]);

  resolveWidget(type: string): Type<any> {
    return this.widgetMap.get(type) ?? PlaceholderComponent;
  }
}
```

### 🔹 How — Lazy Dynamic Loading

```typescript
// Load component ONLY when needed (separate chunk)
async loadWidget(type: string): Promise<Type<any>> {
  switch (type) {
    case 'sales-chart':
      const { SalesChartComponent } = await import('./widgets/sales-chart.component');
      return SalesChartComponent;
    case 'recent-orders':
      const { RecentOrdersComponent } = await import('./widgets/recent-orders.component');
      return RecentOrdersComponent;
    default:
      return PlaceholderComponent;
  }
}
```

### 🔹 Common Interview Traps

1. **"Dynamic components require ViewContainerRef"** — Old approach. `NgComponentOutlet` is simpler and recommended in Angular 17+.

---

## Question 57: Injection Tokens

### 🔹 What
An `InjectionToken` is a way to inject VALUES (not classes) through DI. Useful for configuration, feature flags, or providing non-class dependencies.

### 🔹 How

```typescript
// Define the token
export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL');
export const FEATURE_FLAGS = new InjectionToken<FeatureFlags>('FEATURE_FLAGS');

// Provide at bootstrap
bootstrapApplication(AppComponent, {
  providers: [
    { provide: API_BASE_URL, useValue: 'https://api.example.com/v1' },
    { provide: FEATURE_FLAGS, useValue: { darkMode: true, newDashboard: false } },
  ]
});

// Inject in service/component
@Injectable({ providedIn: 'root' })
export class OrderService {
  private baseUrl = inject(API_BASE_URL);
  private http = inject(HttpClient);

  getOrders() {
    return this.http.get<Order[]>(`${this.baseUrl}/orders`);
  }
}
```

### 🔹 When
- **Environment-specific config** — API URLs, feature flags.
- **Abstract dependencies** — `InjectionToken<Logger>` that can be `ConsoleLogger` or `RemoteLogger`.
- **Third-party integration** — Provide a configured instance of a library.

### 🔹 Common Interview Traps

1. **"Just use environment.ts for config"** — `environment.ts` is static and included in every bundle. InjectionTokens are injectable, testable, and can be overridden at different levels of the DI tree.

---

## Question 58: Angular Compilation Modes (Ivy)

### 🔹 What
**Ivy** is Angular's compilation and rendering engine (default since Angular 9). It compiles each component independently — enabling tree-shaking, lazy loading of individual components, and faster builds.

### 🔹 Key Ivy Features

- **Incremental compilation** — Only recompile changed files.
- **Locality** — Each component is compiled independently (no global knowledge needed).
- **Tree-shakable** — Unused Angular features are removed from the bundle.
- **Standalone support** — Ivy enables standalone components to work without NgModules.

### 🔹 Common Interview Traps

1. **"Ivy is optional"** — No. Ivy has been the ONLY engine since Angular 13. The old engine (View Engine) was removed.
2. **"Ivy makes apps faster"** — Ivy makes builds faster and bundles smaller. Runtime rendering speed is similar to View Engine but with better tree-shaking.

---

## Question 59: Standalone Migration Strategy

### 🔹 What
Migrating an existing NgModule-based app to standalone components.

### 🔹 How — Step by Step

```bash
# 1. Run Angular's migration schematic
ng generate @angular/core:standalone

# This schematic offers 3 modes:
# - convert-to-standalone: Convert components/directives/pipes to standalone
# - prune-ng-modules: Remove unnecessary NgModules
# - standalone-bootstrap: Switch to standalone bootstrap
```

**Manual migration approach:**
```typescript
// Step 1: Add standalone: true to a leaf component (no children)
@Component({
  selector: 'app-user-card',
  standalone: true, // ← Add this
  imports: [NgClass, DatePipe], // ← Move dependencies from module
  template: `...`
})
export class UserCardComponent {}

// Step 2: Remove from NgModule declarations (it's self-contained now)
// Step 3: Import it directly where used
// Step 4: Work up the tree — leaf components first, then parents
```

### 🔹 Common Interview Traps

1. **"Migration is all-or-nothing"** — No. Standalone and NgModule components coexist. Migrate incrementally — one component at a time.

---

## Question 60: SSR & Hydration (High-Level)

### 🔹 What
**SSR (Server-Side Rendering):** Angular renders the initial HTML on the server. The browser receives fully rendered HTML → faster first paint, better SEO.

**Hydration:** After the browser loads the JavaScript bundle, Angular "hydrates" the server-rendered HTML — attaching event listeners and making it interactive WITHOUT destroying and recreating the DOM.

### 🔹 How (Angular 17+)

```typescript
// server.ts — uses @angular/ssr
// Automatically enabled with: ng add @angular/ssr

// app.config.ts
export const appConfig: ApplicationConfig = {
  providers: [
    provideClientHydration(), // ← Enable hydration
    provideRouter(routes),
    provideHttpClient(withFetch()), // Use fetch (not XHR) for SSR compatibility
  ]
};
```

### 🔹 When
- **Public-facing pages** — Landing pages, product pages (SEO critical).
- **NOT internal dashboards** — Admin panels behind auth don't need SEO.

### 🔹 Common Interview Traps

1. **"SSR replaces SPA"** — No. SSR renders the first page on the server. After hydration, the app behaves as a normal SPA.
2. **"Hydration destroys server-rendered DOM"** — Pre-Angular 16 YES (destructive hydration). Angular 16+ uses non-destructive hydration — it REUSES the server-rendered DOM.

---

## Question 61: Handling Large Tables (1000+ Rows)

### 🔹 What
Rendering 1000+ rows of a data table causes performance problems: slow initial render, sluggish scrolling, high memory usage.

### 🔹 How — Virtual Scrolling (CDK)

```typescript
import { ScrollingModule } from '@angular/cdk/scrolling';

@Component({
  standalone: true,
  imports: [ScrollingModule],
  template: `
    <cdk-virtual-scroll-viewport itemSize="48" class="table-viewport">
      <table>
        <tr *cdkVirtualFor="let row of dataSource; trackBy: trackById">
          <td>{{ row.id }}</td>
          <td>{{ row.name }}</td>
          <td>{{ row.total | currency }}</td>
        </tr>
      </table>
    </cdk-virtual-scroll-viewport>
  `,
  styles: [`
    .table-viewport {
      height: 600px;
      overflow-y: auto;
    }
  `]
})
export class VirtualTableComponent {
  dataSource: Order[] = []; // 10,000 rows

  trackById(index: number, item: Order) { return item.id; }
}
```

### 🔹 How It Works
Only the rows visible in the viewport (plus a small buffer) are rendered in the DOM. As the user scrolls, old rows are recycled and new rows are created. 10,000 rows → only ~20 DOM elements at any time.

### 🔹 Common Interview Traps

1. **"Pagination is always better than virtual scrolling"** — Pagination requires API support and multiple requests. Virtual scrolling works with client-side data and gives a smoother UX for power users who need to scan large datasets.
2. **"Just add trackBy for large lists"** — TrackBy avoids unnecessary DOM recreation but ALL DOM elements still exist. For 10K+ rows, you need virtual scrolling to limit the DOM size.

---

## Question 62: Debugging Production Build Issues

### 🔹 What — Common Production-Only Problems

| Problem | Cause | Fix |
|---------|-------|-----|
| Component not found | Not imported in standalone component | Add to `imports` |
| Template errors only in build | AOT catches more errors than dev server | Fix template type errors |
| Missing providers | Service not provided at correct level | Add to `providers` or use `providedIn: 'root'` |
| CSS not applying | View encapsulation scoping | Use `::ng-deep` (carefully) or global styles |
| Lazy chunk fails to load | Incorrect route path or circular import | Check route config and imports |

### 🔹 How — Debug Steps

```bash
# 1. Build with source maps for debugging
ng build --source-map

# 2. Check the bundle for issues
ng build --stats-json
npx webpack-bundle-analyzer dist/my-app/stats.json

# 3. Strict template checking (catches errors early)
# tsconfig.json
{
  "angularCompilerOptions": {
    "strictTemplates": true,
    "strictInjectionParameters": true
  }
}
```

### 🔹 Common Interview Traps

1. **"If it works in dev, it works in prod"** — AOT in production is stricter than JIT in dev. Always build and test production bundles before deploying.
