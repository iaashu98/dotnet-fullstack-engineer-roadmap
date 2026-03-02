# Part 7 — Performance & Optimization

> **Rapid Fire Angular Interview Handbook — Fullstack Developer (2-3 YOE)**
> Angular 18/19 · Standalone · Signals · Modern Control Flow

---

## Question 50: OnPush Optimization Strategy

### 🔹 What
`ChangeDetectionStrategy.OnPush` is the single most impactful performance optimization in Angular. It tells Angular: "Don't check this component unless I say so."

### 🔹 How — The OnPush Checklist

```typescript
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @for (order of orders(); track order.id) {
      <app-order-card [order]="order" />
    }
  `
})
export class OrderListComponent {
  // ✅ Use signals — OnPush friendly
  orders = signal<Order[]>([]);

  // ✅ Use immutable updates
  addOrder(order: Order) {
    this.orders.update(list => [...list, order]); // New array reference
  }

  // ❌ NEVER mutate in place with OnPush
  // this.orders().push(order); // OnPush won't detect this!
}
```

**Rules for OnPush:**
1. All `@Input` data must be immutable (new references on change).
2. Use `async` pipe or signals for reactive data.
3. Never mutate objects/arrays in place.
4. DOM events in this component will trigger CD (this is fine).

### 🔹 When
**Use OnPush on every component.** It should be the default. Add it to every new component.

### 🔹 Common Interview Traps

1. **"OnPush breaks forms"** — No. Reactive forms work fine with OnPush. Template-driven forms can have issues because `ngModel` relies on default CD.
2. **"OnPush means the component never updates"** — No. It updates on: input reference changes, events from within, async pipe emissions, signals, and explicit `markForCheck()`.

---

## Question 51: TrackBy Importance

### 🔹 What
When a list changes, Angular needs to decide: "Is this the same item, a new item, or a removed item?" Without `track`, Angular uses object identity (reference equality). If the reference changes (e.g., new API response), Angular destroys ALL DOM elements and recreates them — even if the data is identical.

### 🔹 How — Performance Impact

```
 List of 1000 orders. API returns same 1000 orders (new array, same data).

 Without track:
 → 1000 DOM elements destroyed
 → 1000 DOM elements created
 → 1000 component instances destroyed + created
 → Visible "flicker" in the UI

 With track order.id:
 → Angular matches by ID
 → 0 DOM elements destroyed
 → 0 DOM elements created
 → Bindings updated in-place (fast)
```

### 🔹 Common Interview Traps

1. **"TrackBy is only for large lists"** — Even small lists benefit. The cost isn't just DOM creation — it's also component lifecycle (ngOnInit/ngOnDestroy running unnecessarily).

---

## Question 52: Reducing Change Detection Cycles

### 🔹 What — Strategies

| Strategy | How | Impact |
|----------|-----|--------|
| **OnPush** | Skip components with unchanged inputs | 50-90% fewer checks |
| **Signals** | Update only bindings reading specific signal | More precise than OnPush |
| **Pure pipes** | Cache pipe output (memoized) | Avoid expensive transforms on every CD |
| **runOutsideAngular** | Run code outside Zone.js | Prevent CD for animations, timers, polling |
| **detach/reattach** | `ChangeDetectorRef.detach()` | Complete control over when CD runs |

### 🔹 How — runOutsideAngular

```typescript
@Component({ ... })
export class LiveChartComponent implements OnInit {
  private ngZone = inject(NgZone);

  ngOnInit() {
    // This timer runs OUTSIDE Angular's zone
    // → Does NOT trigger change detection every 100ms
    this.ngZone.runOutsideAngular(() => {
      setInterval(() => {
        this.updateChartAnimation(); // Frequent animation updates
      }, 100);
    });

    // When you DO need Angular to notice a change:
    this.ngZone.run(() => {
      this.chartData.set(newData); // This triggers CD
    });
  }
}
```

### 🔹 How — Pure Pipes

```typescript
// Pure pipe — only recalculates when input REFERENCE changes
@Pipe({ name: 'sortOrders', standalone: true, pure: true })
export class SortOrdersPipe implements PipeTransform {
  transform(orders: Order[], sortBy: string): Order[] {
    // This expensive sort only runs when 'orders' array reference changes
    return [...orders].sort((a, b) => a[sortBy] - b[sortBy]);
  }
}
```

```html
<!-- Without pure pipe: sort runs on EVERY change detection cycle -->
<!-- With pure pipe: sort runs only when orders array reference changes -->
@for (order of orders() | sortOrders:'total'; track order.id) {
  <app-order-row [order]="order" />
}
```

### 🔹 Common Interview Traps

1. **"Pure pipes are always better"** — Pure pipes only recalculate when input reference changes. If you mutate the array, the pipe won't run. Use immutable patterns (new arrays).

---

## Question 53: Bundle Size Optimization

### 🔹 What — Strategies (Angular 17+)

| Strategy | Impact |
|----------|--------|
| **Lazy loading** | Initial bundle only loads shell. Features load on-demand. |
| **Tree-shaking** | Dead code removed automatically (esbuild in Angular 17+). |
| **Standalone components** | Fine-grained imports — no importing entire module. |
| **Source maps** | Only in development. Disable for production. |
| **Compression** | Enable Brotli/gzip at the server level. |
| **Bundle analyzer** | `ng build --stats-json` + `webpack-bundle-analyzer` to find what's big. |

### 🔹 How — Analyze Your Bundle

```bash
# Generate bundle stats
ng build --stats-json

# Visualize
npx webpack-bundle-analyzer dist/my-app/stats.json
```

### 🔹 Common Interview Traps

1. **"Angular apps are always large"** — Angular 17+ with esbuild, tree-shaking, and standalone components produces competitive bundle sizes. A hello-world standalone app is ~50KB gzipped.

---

## Question 54: Signal Performance Benefits

### 🔹 What
Signals offer **fine-grained reactivity** — Angular knows exactly WHICH binding needs updating, skipping the entire component tree walk.

### 🔹 How — Comparison

```
 Zone.js + Default CD:
 ┌────────────────────────────────────┐
 │ Event fires                        │
 │ → Check AppComponent (40 bindings)│
 │ → Check Dashboard (30 bindings)   │
 │ → Check Chart (20 bindings)       │
 │ → Check Sidebar (25 bindings)     │
 │ → Check Footer (10 bindings)      │
 │ Total: 125 binding checks         │
 └────────────────────────────────────┘

 Signals + Zoneless:
 ┌────────────────────────────────────┐
 │ counter.set(5)                     │
 │ → Update {{ counter() }} binding  │
 │ Total: 1 binding check             │
 └────────────────────────────────────┘
```

### 🔹 Common Interview Traps

1. **"Signals make Angular fast"** — Signals make Angular MORE EFFICIENT by reducing unnecessary work. If your app has 10 components, the difference is negligible. At 500+ components with heavy re-rendering, Signals + OnPush is dramatically better.

---

## Question 55: Profiling Angular Apps

### 🔹 How

**Angular DevTools (Chrome Extension):**
- **Component tree** — See component hierarchy, inputs, outputs.
- **Change detection profiler** — Visualize how long CD takes per component.
- **Flame chart** — Identify slow components.

**Chrome DevTools Performance:**
```
1. Open DevTools → Performance tab
2. Click Record
3. Perform the action (scroll, click, navigate)
4. Stop recording
5. Look for:
   - Long "Scripting" blocks (JavaScript execution)
   - "Rendering" blocks (layout/paint)
   - Zone.js "zone-run" markers
```

**Programmatic Profiling:**
```typescript
// Log change detection cycles
constructor(private zone: NgZone) {
  this.zone.onStable.subscribe(() => {
    console.log('CD cycle completed at', performance.now());
  });
}
```

### 🔹 Common Interview Traps

1. **"Slow app = slow API"** — Often the bottleneck is client-side: too many CD cycles, unoptimized lists, excessive DOM manipulation, or large bundles. Profile before guessing.
