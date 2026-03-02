# Part 1 — Core Fundamentals

> **Rapid Fire Angular Interview Handbook — Fullstack Developer (2-3 YOE)**
> Angular 18/19 · Standalone · Signals · Modern Control Flow

---

## Question 1: What Is Angular Really?

### 🔹 What
Angular is a **full-featured, opinionated platform** for building single-page applications. Think of it as three engines working together:

1. **Reactive UI Engine** — Takes your component tree and keeps the DOM in sync with your data. When data changes, Angular figures out what parts of the DOM need updating and patches them.
2. **Dependency Injection Container** — A runtime system that wires up your services, HTTP clients, guards, and interceptors. You declare what you need, Angular delivers it.
3. **Module/Routing System** — Manages navigation, lazy loading, and code organization at scale.

Unlike React (a library focused on the view layer), Angular ships with **everything built-in**: forms, HTTP, routing, animations, testing utilities, internationalization. You don't assemble a stack — the stack is Angular.

### 🔹 Why
Google built Angular to solve enterprise frontend problems:
- **Consistent architecture** across teams — every Angular project looks the same.
- **Built-in tooling** — CLI, schematics, build system (esbuild in v17+), test runner.
- **TypeScript-first** — not optional, not an addon. Angular IS TypeScript.
- **Long-term stability** — predictable release cycle, backward compatibility, migration schematics.

### 🔹 When
**Use Angular when:**
- Enterprise apps with 10+ developers — consistency matters more than flexibility.
- Complex form-heavy apps (admin dashboards, CRMs, ERPs).
- Backend-heavy teams (like .NET shops) — Angular's structure maps well to backend thinking.
- Long-lived projects (3-5+ year lifespan) — Angular's stability and migration tooling pay off.

**Avoid Angular when:**
- Small marketing site or landing page — too heavy.
- Team is 1-2 developers who prefer flexibility — React/Vue is lighter.
- Content-heavy site (blog, docs) — Next.js or Astro is better.

### 🔹 How — Under the Hood

```
Your Code (TypeScript + Templates)
        │
        ▼
   Angular Compiler (NGC)
        │
        ▼
   JavaScript (Ivy instructions)
        │
        ▼
   Angular Runtime
   ├── Change Detection (checks bindings)
   ├── DI Container (resolves dependencies)
   ├── Zone.js (or Signals in zoneless mode)
   └── Renderer (patches the DOM)
```

Angular doesn't use a Virtual DOM like React. Instead, Ivy compiles each template into **a set of instructions** that directly create and update DOM elements. There's no diffing step — the compiler knows at build time exactly which DOM nodes to update when data changes.

### 🔹 Example — Minimal Angular 19 App

```typescript
// app.component.ts (standalone)
import { Component } from '@angular/core';

@Component({
  selector: 'app-root',
  standalone: true,
  template: `
    <h1>{{ title }}</h1>
    <p>Request count: {{ requestCount }}</p>
    <button (click)="refresh()">Refresh</button>
  `
})
export class AppComponent {
  title = 'Inventory Dashboard';
  requestCount = 0;

  refresh() {
    this.requestCount++;
    // Trigger API call...
  }
}
```

```typescript
// main.ts — bootstrapping standalone
import { bootstrapApplication } from '@angular/platform-browser';
import { AppComponent } from './app/app.component';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { routes } from './app/app.routes';

bootstrapApplication(AppComponent, {
  providers: [
    provideHttpClient(),
    provideRouter(routes),
  ]
});
```

No `AppModule`. No `NgModule`. Pure standalone bootstrap. This is **Angular 19 default**.

### 🔹 Common Interview Traps

1. **"Angular uses Virtual DOM"** — No. Angular uses Ivy's incremental DOM approach. The compiler generates instructions that directly manipulate the DOM. No virtual tree diffing.
2. **"Angular is just a framework"** — It's a platform. It includes CLI, build system, test utilities, language service (IDE support), and schematics (code generation).
3. **"Angular is slow because it's big"** — Angular 17+ uses esbuild, tree-shaking is aggressive, and standalone components enable fine-grained lazy loading. Bundle sizes are competitive.

---

## Question 2: SPA Architecture

### 🔹 What
A **Single-Page Application** loads ONE HTML page and dynamically updates content without full-page reloads. The browser downloads the Angular bundle once, then the router handles navigation client-side. Only data (JSON) travels over the network after the initial load — not HTML pages.

### 🔹 Why
- **Faster navigation** — no full page reload, no white flash.
- **Rich interactivity** — complex UI state (modals, tabs, filters) survives navigation.
- **Backend decoupling** — backend serves JSON APIs, frontend is independent.

### 🔹 How

```
 Traditional MPA:                    Angular SPA:
 ┌──────────┐                       ┌──────────┐
 │ Browser   │                       │ Browser   │
 │ GET /home │ → Full HTML           │ GET /     │ → index.html + JS bundle
 │ GET /users│ → Full HTML           │ Navigate  │ → Router swaps component
 │ GET /edit │ → Full HTML           │ /users    │ → API call for JSON only
 └──────────┘                       └──────────┘
```

### 🔹 Common Interview Traps

1. **"SPA means no server rendering"** — Angular supports SSR with `@angular/ssr` (Angular Universal). You get both: SSR for initial load + SPA behavior after hydration.
2. **"SPA is always better"** — For SEO-critical content sites, SPA without SSR is worse. For admin dashboards behind auth, SPA is perfect.

---

## Question 3: Angular Compilation Process

### 🔹 What
Angular has TWO compilation phases:

1. **TypeScript Compilation** — `.ts` → `.js` (handled by `tsc` and esbuild).
2. **Template Compilation** — Your HTML templates are compiled into JavaScript instructions by the **Angular Compiler (NGC/Ivy)** at build time.

### 🔹 Why
By compiling templates at build time, Angular catches errors early (template type-checking) and generates optimized code that the runtime just executes — no parsing HTML at runtime.

### 🔹 How — AOT vs JIT

| Mode | When Templates Compile | Used For |
|------|----------------------|----------|
| **AOT** (Ahead-of-Time) | At build time (`ng build`) | Production (default since Angular 9) |
| **JIT** (Just-in-Time) | At runtime in the browser | Dev only (legacy, not recommended) |

**AOT benefits:**
- Template errors caught at build time.
- Smaller bundle (no need to ship the compiler to the browser).
- Faster rendering (templates are pre-compiled).
- Better security (templates not parsed as strings at runtime).

**Angular 17+ uses esbuild + Vite for dev server:**
```
ng serve → esbuild (fast compilation) → browser
ng build → esbuild + AOT → optimized production bundle
```

### 🔹 Common Interview Traps

1. **"JIT is used in production"** — No. AOT is the default and required for production since Angular 9.
2. **"AOT makes the app faster at runtime"** — It makes **startup** faster (no compilation step in browser). Runtime rendering speed is the same.

---

## Question 4: Standalone Components (Deep Dive)

### 🔹 What
A **standalone component** is a component that declares its own dependencies directly, without needing an `NgModule`. It's self-contained.

```typescript
@Component({
  selector: 'app-user-card',
  standalone: true, // ← This is the key
  imports: [CommonModule, RouterLink], // ← Declares own dependencies
  template: `
    <div class="card">
      <h3>{{ user.name }}</h3>
      <a [routerLink]="['/users', user.id]">View Profile</a>
    </div>
  `
})
export class UserCardComponent {
  @Input() user!: User;
}
```

### 🔹 Why
NgModules were Angular's original way to organize code. But they introduced **unnecessary boilerplate**:
- Every component needed to be declared in exactly ONE module.
- Sharing components required exporting from modules and importing modules.
- Circular module dependencies were a common pain.

Standalone components solve all of this. Each component is **self-describing** — it lists what it needs.

### 🔹 When
**Always use standalone in Angular 18/19.** It's the default.

The `standalone: true` flag is no longer even needed in Angular 19 — all components are standalone by default. You only set `standalone: false` if you're maintaining a legacy NgModule-based codebase.

### 🔹 How — What Changed Internally

```
 NgModule world:                    Standalone world:
 ┌─────────────────┐                ┌─────────────────┐
 │   AppModule      │                │   AppComponent   │
 │   ├ declarations │                │   imports: [     │
 │   │  └ UserCard  │                │     RouterLink,  │
 │   ├ imports      │                │     DatePipe,    │
 │   │  └ CommonMod │                │   ]              │
 │   └ exports      │                └─────────────────┘
 └─────────────────┘
 UserCard belongs to                 UserCard is
 AppModule. Can't be                 self-contained.
 used elsewhere                      Import anywhere.
 without exporting.
```

### 🔹 Common Interview Traps

1. **"Standalone means no modules at all"** — You can still use NgModules for grouping. `imports: [SomeModule]` works in standalone components. But you don't NEED modules.
2. **"standalone: true is a runtime flag"** — It's a compile-time flag. The compiler uses it to determine dependency resolution strategy.

---

## Question 5: Modules vs Standalone

### 🔹 What

| Aspect | NgModule | Standalone |
|--------|----------|------------|
| Declaration | Components declared inside module's `declarations` array | Component declares its own `imports` |
| Sharing | Export from module, import the module elsewhere | Just import the component directly |
| Lazy loading | Lazy load entire modules | Lazy load individual components or routes |
| Boilerplate | High — module file, declaration, export, import | Low — component is self-sufficient |
| Default in Angular 19 | Legacy | Default |

### 🔹 When — Migration Strategy

**New apps:** Always standalone. No NgModules.

**Existing apps:** Migrate incrementally:
1. New components → standalone.
2. Existing components → add `standalone: true`, move `imports` from module to component.
3. Use `importProvidersFrom()` to bridge module-based providers into standalone bootstrap.

```typescript
// Bridging a legacy module's providers into standalone bootstrap
bootstrapApplication(AppComponent, {
  providers: [
    importProvidersFrom(LegacyAuthModule), // Bring in providers from old module
    provideRouter(routes),
  ]
});
```

### 🔹 Common Interview Traps

1. **"Modules are deprecated"** — Not officially deprecated, but standalone is the recommended default. Modules still work.
2. **"You can't lazy load without modules"** — You can lazy load standalone components directly via `loadComponent` in route config.

---

## Question 6: Component Anatomy

### 🔹 What
An Angular component is a **TypeScript class + HTML template + optional CSS**:

```typescript
@Component({
  selector: 'app-order-table', // CSS selector for using in templates
  standalone: true,
  imports: [DatePipe, CurrencyPipe, NgClass],
  templateUrl: './order-table.component.html', // Or inline `template:`
  styleUrl: './order-table.component.css',     // Scoped styles
  changeDetection: ChangeDetectionStrategy.OnPush, // Performance optimization
})
export class OrderTableComponent implements OnInit, OnDestroy {
  @Input() orders: Order[] = [];           // Data IN from parent
  @Output() orderSelected = new EventEmitter<Order>(); // Events OUT to parent

  private destroy$ = new Subject<void>();

  ngOnInit() {
    // Setup logic — API calls, subscriptions
  }

  selectOrder(order: Order) {
    this.orderSelected.emit(order);
  }

  ngOnDestroy() {
    this.destroy$.next();
    this.destroy$.complete();
  }
}
```

### 🔹 How — The Decorator Metadata

The `@Component` decorator tells the Angular compiler:
- **selector** — How to use this component in HTML (`<app-order-table>`).
- **template/templateUrl** — What HTML to render.
- **styles/styleUrl** — Scoped CSS (Angular uses attribute selectors to scope styles to THIS component only — no CSS leaking).
- **changeDetection** — How Angular checks this component for changes.
- **imports** — What directives, pipes, and other components this component uses (standalone mode).

### 🔹 Common Interview Traps

1. **"Styles are global"** — No. Angular scopes component styles using `_ngcontent-xyz` attributes. Styles don't leak to parent or sibling components.
2. **"Components and directives are different things"** — A component IS a directive (with a template). `@Component` extends `@Directive`.

---

## Question 7: Template Syntax

### 🔹 What
Angular templates are HTML with Angular-specific syntax for binding data, handling events, and controlling DOM structure.

### 🔹 How — Binding Types

```html
<!-- 1. TEXT INTERPOLATION — {{ expression }} -->
<h1>{{ user.name }}</h1>
<p>Total: {{ orders.length * pricePerUnit | currency }}</p>

<!-- 2. PROPERTY BINDING — [property]="expression" -->
<img [src]="user.avatarUrl" [alt]="user.name">
<button [disabled]="isLoading">Submit</button>
<app-chart [data]="salesData"></app-chart>

<!-- 3. EVENT BINDING — (event)="handler($event)" -->
<button (click)="save()">Save</button>
<input (keyup.enter)="search()" (input)="onInputChange($event)">

<!-- 4. TWO-WAY BINDING — [(ngModel)]="property" -->
<input [(ngModel)]="searchTerm">
<!-- Equivalent to: [ngModel]="searchTerm" (ngModelChange)="searchTerm = $event" -->

<!-- 5. ATTRIBUTE BINDING — [attr.name]="expression" -->
<td [attr.colspan]="columnSpan">Total</td>

<!-- 6. CLASS BINDING — [class.name]="condition" -->
<div [class.active]="isActive" [class.error]="hasError">Status</div>

<!-- 7. STYLE BINDING — [style.property]="expression" -->
<div [style.width.%]="progress" [style.background-color]="statusColor">
  {{ progress }}%
</div>
```

### 🔹 Common Interview Traps

1. **"Interpolation and property binding are the same"** — Interpolation is for inserting text content. Property binding sets DOM properties. `<img src="{{ url }}">` works but `<img [src]="url">` is preferred — property binding handles non-string types correctly.
2. **"Two-way binding works on any element"** — Only works with components/directives that implement `@Input() + @Output()` with the `[name] + (nameChange)` convention. `[(ngModel)]` requires `FormsModule`.

---

## Question 8: @Input and @Output

### 🔹 What
**`@Input()`** — Data flows DOWN from parent to child.
**`@Output()`** — Events flow UP from child to parent.

This is Angular's **one-way data flow** model. Data flows down, events bubble up.

### 🔹 How

```typescript
// CHILD: user-card.component.ts
@Component({
  selector: 'app-user-card',
  standalone: true,
  template: `
    <div class="card" (click)="onSelect()">
      <h3>{{ user.name }}</h3>
      <span [class.active]="isHighlighted">{{ user.role }}</span>
    </div>
  `
})
export class UserCardComponent {
  @Input({ required: true }) user!: User; // Angular 16+ required inputs
  @Input() isHighlighted = false;         // Optional with default

  @Output() selected = new EventEmitter<User>();

  onSelect() {
    this.selected.emit(this.user);
  }
}
```

```html
<!-- PARENT: user-list.component.html -->
@for (user of users; track user.id) {
  <app-user-card
    [user]="user"
    [isHighlighted]="user.id === selectedId"
    (selected)="onUserSelected($event)"
  />
}
```

### 🔹 Angular 17+ — Input Signals

```typescript
// New signal-based inputs (Angular 17.1+)
export class UserCardComponent {
  user = input.required<User>();         // Signal input (required)
  isHighlighted = input(false);          // Signal input with default

  // Access via .user() — it's a signal!
  displayName = computed(() => `${this.user().firstName} ${this.user().lastName}`);
}
```

### 🔹 Common Interview Traps

1. **"@Output sends data to parent"** — Technically, @Output emits events. The parent subscribes to events. Data flows through the event payload.
2. **"Input changes are always detected"** — With OnPush, Angular only detects changes when the INPUT REFERENCE changes. Mutating an object/array doesn't trigger change detection.

---

## Question 9: Dependency Injection Basics

### 🔹 What
Angular's DI system is a **hierarchical container** that creates and delivers service instances to components. You declare "I need X" → Angular's injector provides it.

### 🔹 How — The DI Tree

```
 Root Injector (Application-wide)
 ├── AuthService (singleton)
 ├── HttpClient (singleton)
 ├── Router (singleton)
 │
 ├── Component A Injector
 │   └── UserFormService (one per component A instance)
 │
 └── Component B Injector
     └── (inherits from root)
```

```typescript
// Service — providedIn: 'root' makes it a singleton
@Injectable({ providedIn: 'root' })
export class AuthService {
  private currentUser = signal<User | null>(null);

  readonly isLoggedIn = computed(() => this.currentUser() !== null);

  login(credentials: LoginRequest): Observable<User> {
    return this.http.post<User>('/api/auth/login', credentials).pipe(
      tap(user => this.currentUser.set(user))
    );
  }
}
```

```typescript
// Component — injects the service
@Component({ ... })
export class DashboardComponent {
  private auth = inject(AuthService); // Modern injection (Angular 14+)

  userName = computed(() => this.auth.currentUser()?.name ?? 'Guest');
}
```

### 🔹 When — Scope Decisions

| Scope | How | Use Case |
|-------|-----|----------|
| **Root singleton** | `@Injectable({ providedIn: 'root' })` | Auth, config, HTTP, state — shared across entire app |
| **Component-level** | `providers: [MyService]` in `@Component` | Service instance per component (e.g., form state) |
| **Route-level** | `providers: [MyService]` in route config | Service instance per lazy-loaded route |

### 🔹 Common Interview Traps

1. **"providedIn: 'root' creates the service immediately"** — No. It's lazy. The service is created only when first injected. If nothing injects it, it's tree-shaken from the bundle.
2. **"inject() and constructor injection are the same"** — Functionally yes. But `inject()` can be used in functions (not just classes), which enables **functional guards, resolvers, and interceptors**.

---

## Question 10: Angular Folder Structure Best Practices

### 🔹 What — Feature-Based Structure

```
src/app/
├── core/                          # Singleton services, guards, interceptors
│   ├── auth/
│   │   ├── auth.service.ts
│   │   ├── auth.guard.ts
│   │   └── auth.interceptor.ts
│   ├── api/
│   │   └── api.interceptor.ts
│   └── core.providers.ts          # All core providers for bootstrapping
│
├── shared/                        # Reusable components, directives, pipes
│   ├── components/
│   │   ├── data-table/
│   │   ├── confirm-dialog/
│   │   └── loading-spinner/
│   ├── directives/
│   │   └── click-outside.directive.ts
│   └── pipes/
│       └── time-ago.pipe.ts
│
├── features/                      # Feature modules (lazy loaded)
│   ├── dashboard/
│   │   ├── dashboard.component.ts
│   │   ├── dashboard.routes.ts
│   │   └── widgets/
│   │       ├── sales-chart/
│   │       └── recent-orders/
│   ├── users/
│   │   ├── user-list/
│   │   ├── user-detail/
│   │   └── users.routes.ts
│   └── orders/
│       ├── order-list/
│       ├── order-form/
│       └── orders.routes.ts
│
├── app.component.ts
├── app.routes.ts
└── app.config.ts                  # Application providers
```

### 🔹 Why This Structure

- **core/** — Singleton services. Imported once at bootstrap. Never duplicated.
- **shared/** — Reusable UI. Imported by any feature that needs it.
- **features/** — Each feature is lazy-loaded independently. One team can own one feature.

### 🔹 Common Interview Traps

1. **"Put everything in app/ root"** — Flat structure breaks at 20+ components. Feature-based scales.
2. **"Shared services go in shared/"** — No. Shared is for REUSABLE UI (components, pipes, directives). Singleton services go in `core/`.

---

## Question 11: CLI Workflow

### 🔹 What
The Angular CLI (`ng`) is not optional — it's integral to the platform.

### 🔹 Key Commands

```bash
# Create new project (standalone default in Angular 19)
ng new inventory-dashboard --style=scss --routing

# Generate standalone component
ng generate component features/users/user-list --standalone

# Generate service
ng generate service core/auth/auth

# Generate guard (functional by default in modern Angular)
ng generate guard core/auth/auth --functional

# Dev server (esbuild + Vite in Angular 17+)
ng serve

# Production build (AOT, tree-shaking, minification)
ng build --configuration=production

# Run tests
ng test

# Add Angular Material
ng add @angular/material
```

### 🔹 Common Interview Traps

1. **"You can build Angular without the CLI"** — Technically yes, but nobody does. The CLI handles compilation, bundling, testing, and generation. Fighting it is wasted effort.
2. **"ng serve and ng build produce the same output"** — No. `ng serve` uses esbuild dev server (fast, no full optimization). `ng build` produces optimized, tree-shaken, minified production bundles.

---

## Question 12: New Control Flow Syntax (@if, @for, @switch)

### 🔹 What
Angular 17 introduced a **new built-in control flow** that replaces `*ngIf`, `*ngFor`, and `*ngSwitch`. It's template syntax, not directives — faster, cleaner, and no imports required.

### 🔹 Why
The old structural directives had problems:
- Required importing `CommonModule` or `NgIf`/`NgFor` in every component.
- `*ngIf` with `else` was awkward: `*ngIf="condition; else noData"` + `<ng-template #noData>`.
- No native `@empty` for empty list handling.
- Performance: directive-based control flow has overhead from Angular's directive matching.

### 🔹 How — Comparison

```html
<!-- ❌ OLD (Angular 16 and earlier) -->
<div *ngIf="isLoggedIn; else loginPrompt">
  Welcome, {{ user.name }}
</div>
<ng-template #loginPrompt>
  <p>Please log in</p>
</ng-template>

<ul>
  <li *ngFor="let order of orders; trackBy: trackByOrderId">
    {{ order.id }} — {{ order.total | currency }}
  </li>
</ul>

<div [ngSwitch]="status">
  <p *ngSwitchCase="'active'">Active</p>
  <p *ngSwitchCase="'inactive'">Inactive</p>
  <p *ngSwitchDefault>Unknown</p>
</div>
```

```html
<!-- ✅ NEW (Angular 17+) — No imports needed -->
@if (isLoggedIn) {
  <div>Welcome, {{ user.name }}</div>
} @else {
  <p>Please log in</p>
}

@for (order of orders; track order.id) {
  <li>{{ order.id }} — {{ order.total | currency }}</li>
} @empty {
  <p>No orders found.</p>
}

@switch (status) {
  @case ('active') { <p>Active</p> }
  @case ('inactive') { <p>Inactive</p> }
  @default { <p>Unknown</p> }
}
```

### 🔹 Key Differences

| Feature | Old (`*ngIf/*ngFor`) | New (`@if/@for`) |
|---------|---------------------|-----------------|
| Import required | Yes (`CommonModule` or individual) | No |
| `@empty` block | Not available | `@empty` for empty lists |
| `@else if` | Requires nested `*ngIf` | Native `@else if` |
| `track` expression | `trackBy` function reference | Inline `track` expression |
| Performance | Directive overhead | Compiled directly into instructions |
| Type narrowing | Limited | Full TypeScript type narrowing |

### 🔹 Example — Dashboard with New Control Flow

```html
<!-- dashboard.component.html -->
@if (isLoading()) {
  <app-loading-spinner />
} @else if (error()) {
  <div class="error-banner">
    <p>{{ error() }}</p>
    <button (click)="retry()">Retry</button>
  </div>
} @else {
  <h2>Orders ({{ orders().length }})</h2>

  @for (order of orders(); track order.id) {
    <app-order-card
      [order]="order"
      [isSelected]="order.id === selectedOrderId()"
      (click)="selectOrder(order)"
    />
  } @empty {
    <div class="empty-state">
      <p>No orders yet. Create your first order.</p>
      <button routerLink="/orders/new">+ New Order</button>
    </div>
  }

  @switch (selectedOrder()?.status) {
    @case ('pending') {
      <app-pending-actions [order]="selectedOrder()!" />
    }
    @case ('shipped') {
      <app-tracking-info [order]="selectedOrder()!" />
    }
    @default {
      <p>Select an order to view details.</p>
    }
  }
}
```

### 🔹 Common Interview Traps

1. **"@for track is optional"** — No. `track` is **required** in `@for`. It's how Angular identifies which items changed. Without it, Angular can't efficiently update the DOM.
2. **"`*ngFor` is deprecated"** — Not deprecated, but the new syntax is strongly recommended. Migration schematics exist: `ng generate @angular/core:control-flow`.
3. **"@if creates a container element"** — No. `@if` is structural — it doesn't add a wrapping element. The content appears directly in the DOM.

---

## Question 13: Data Binding Types (Deep Dive)

### 🔹 What

Angular has **four binding directions**:

```
 Component Class  ←→  Template (DOM)

 1. Property binding:     Class → Template      [property]="value"
 2. Event binding:        Template → Class      (event)="handler()"
 3. Two-way binding:      Class ↔ Template      [(ngModel)]="value"
 4. Interpolation:        Class → Template      {{ expression }}
```

### 🔹 How — What's Actually Happening

**Property binding** is NOT setting HTML attributes:
```html
<!-- This sets the DOM PROPERTY, not the HTML attribute -->
<input [value]="userName">

<!-- The DOM property "value" is updated. The HTML attribute stays as initial. -->
<!-- DOM properties are live. HTML attributes are initial values. -->
```

**Event binding** wraps the handler in Zone.js's zone (unless zoneless):
```html
<!-- Angular wraps this so Zone.js detects it → triggers change detection -->
<button (click)="save()">Save</button>

<!-- Zone.js patches addEventListener → knows "something happened" → runs CD -->
```

**Two-way binding** is syntactic sugar:
```html
<!-- This: -->
<input [(ngModel)]="searchTerm">

<!-- Desugars to: -->
<input [ngModel]="searchTerm" (ngModelChange)="searchTerm = $event">
```

### 🔹 Common Interview Traps

1. **"Property binding and attribute binding are the same"** — No. Properties are DOM runtime values. Attributes are HTML initial values. `[disabled]="false"` removes the property. `[attr.disabled]="null"` removes the attribute.
2. **"Interpolation works for all types"** — Interpolation calls `.toString()`. For boolean DOM properties (like `disabled`), use property binding: `[disabled]="isLoading"`, not `disabled="{{ isLoading }}"`.
