# Part 2 — Components & Change Detection

> **Rapid Fire Angular Interview Handbook — Fullstack Developer (2-3 YOE)**
> Angular 18/19 · Standalone · Signals · Modern Control Flow

---

## Question 14: Change Detection — The Core Concept

### 🔹 What
Change detection (CD) is Angular's mechanism for **keeping the DOM in sync with your component data**. When data changes, Angular walks the component tree, checks every binding expression, and updates the DOM wherever the expression result changed.

Think of it as a **synchronization loop**:
```
 User clicks button
       │
       ▼
 Zone.js detects async event
       │
       ▼
 Angular starts change detection
       │
       ▼
 Walk component tree (top → bottom)
       │
 For each component:
   Check every {{ expression }} and [binding]
   If value changed → update DOM
       │
       ▼
 Done — DOM is in sync
```

### 🔹 Why
In a backend world, you render once and send HTML. In Angular, the page is alive — data can change at any moment (API response, user input, timer). Angular needs to know WHEN and WHERE data changed to update only the affected DOM nodes.

### 🔹 How — The Default Strategy

**Default change detection** checks EVERY component in the tree on EVERY cycle:
```
         AppComponent           ← Checked
        /            \
   DashboardComponent  SidebarComponent    ← Both checked
      /        \
 ChartWidget  OrderTable   ← Both checked
```

A single button click triggers 6 component checks — even if only `ChartWidget` data changed.

**What triggers a CD cycle:**
1. DOM events (click, input, keyup)
2. HTTP responses
3. Timers (setTimeout, setInterval)
4. WebSocket messages
5. Promise resolutions

### 🔹 Common Interview Traps

1. **"Change detection only runs when data changes"** — No. Default CD runs when ANY async event happens, even if no data changed. It checks everything to find out.
2. **"Angular checks the whole DOM"** — No. Angular checks binding expressions ({{ }}, [property]), not the entire DOM. Unbound HTML is never rechecked.

---

## Question 15: Default vs OnPush Strategy

### 🔹 What

| Strategy | Checks When | Scope |
|----------|-------------|-------|
| **Default** | Every async event triggers checking this component and ALL descendants | Checks all bindings every cycle |
| **OnPush** | Only when: (1) @Input reference changes, (2) Event handler fires in this component, (3) Async pipe emits, (4) `markForCheck()` called | Skips component if none of these happened |

### 🔹 Why OnPush Matters
In a dashboard with 200 components, default CD checks ALL 200 on every click. With OnPush, Angular skips components whose inputs haven't changed — potentially checking only 5-10 components.

### 🔹 How

```typescript
@Component({
  selector: 'app-order-card',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush, // ← THE KEY
  template: `
    <div class="card">
      <h3>{{ order.id }}</h3>
      <p>{{ order.total | currency }}</p>
    </div>
  `
})
export class OrderCardComponent {
  @Input() order!: Order;
}
```

**OnPush rules:**
```
 OnPush component is SKIPPED during CD unless:

 1. @Input reference changed
    parent: [order]="newOrderObject"  ← new reference = checked
    parent: this.order.total = 99     ← mutation = NOT detected ⚠️

 2. Event originates from within this component
    <button (click)="doStuff()">  ← click from THIS component = checked

 3. Async pipe emits a new value
    {{ data$ | async }}  ← new emission = markForCheck() called automatically

 4. Manually calling markForCheck()
    this.cdr.markForCheck();  ← forces this component to be checked
```

### 🔹 The Mutation Trap

```typescript
// ❌ BREAKS OnPush — mutating the same object reference
updateOrder() {
  this.order.status = 'shipped'; // Same reference, OnPush won't detect this!
}

// ✅ WORKS — creating a new reference
updateOrder() {
  this.order = { ...this.order, status: 'shipped' }; // New object = new reference
}
```

### 🔹 Common Interview Traps

1. **"OnPush means the component only runs once"** — No. It runs whenever an @Input reference changes, a DOM event fires inside it, an async pipe emits, or `markForCheck()` is called.
2. **"Just use OnPush everywhere"** — Only if you follow immutable data patterns. If you mutate objects/arrays in place, OnPush will silently miss updates. This is the #1 OnPush bug.
3. **"markForCheck triggers change detection immediately"** — No. It marks the component (and ancestors) as dirty. CD runs on the next cycle — not immediately.

---

## Question 16: Zone.js — What It Does

### 🔹 What
Zone.js is a library that **monkey-patches all async browser APIs** (setTimeout, addEventListener, fetch, Promise, etc.). It wraps them so Angular knows "something async happened → time to run change detection."

### 🔹 How

```
 Without Zone.js:
 User clicks button → handler runs → ... Angular has no idea → DOM stale

 With Zone.js:
 User clicks button → Zone.js wraps addEventListener
                    → handler runs → Zone.js says "async task finished"
                    → Angular runs change detection → DOM updated
```

Zone.js patches:
- `setTimeout` / `setInterval`
- `addEventListener` (all DOM events)
- `Promise.prototype.then`
- `fetch` / `XMLHttpRequest`
- `requestAnimationFrame`
- WebSocket events

### 🔹 Why It's Magical (and Costly)
**Magic:** You never explicitly tell Angular "data changed, update the view." Just change a property, and the view updates. Zone.js handles the "when."

**Cost:**
- Patches EVERY async API — adds overhead.
- Triggers CD on EVERY async event — even irrelevant ones.
- Bundle size: ~13KB minified.
- Some third-party libraries don't work well with Zone.js patching.

### 🔹 Common Interview Traps

1. **"Zone.js is part of Angular"** — No. It's a separate library. Angular uses it. Angular 18+ supports zoneless mode (experimental) where Signals replace Zone.js.
2. **"Removing Zone.js breaks everything"** — Only if you rely on automatic change detection. With signals, Angular knows exactly which binding to update — no Zone.js needed.

---

## Question 17: Zoneless Angular (Conceptual)

### 🔹 What
Angular 18 introduced **experimental zoneless change detection**. Instead of Zone.js detecting "something async happened," Angular uses **Signals** to know exactly WHAT changed and updates only that binding.

### 🔹 How

```
 Zone.js approach:                  Zoneless + Signals approach:
 ┌────────────────────┐             ┌────────────────────┐
 │ Async event → Run  │             │ signal.set(value)  │
 │ CD on ENTIRE tree  │             │ → Only bindings    │
 │                    │             │   reading this     │
 │ Check ALL bindings │             │   signal update    │
 │ Update changed DOM │             │                    │
 └────────────────────┘             └────────────────────┘
 Checks 200 components              Checks 3 bindings
```

**Enable zoneless (Angular 18+):**
```typescript
// main.ts
bootstrapApplication(AppComponent, {
  providers: [
    provideExperimentalZonelessChangeDetection(), // No Zone.js
    provideRouter(routes),
  ]
});
```

### 🔹 When
- **Angular 18:** Experimental. Use in new apps for exploration.
- **Angular 19:** Developer preview. More stable. Viable for greenfield projects.
- **Production recommendation (2025):** Keep Zone.js unless you're fully signal-based.

### 🔹 Common Interview Traps

1. **"Zoneless means no change detection"** — No. Change detection still runs. It's just triggered by signals instead of Zone.js.
2. **"Zoneless is production-ready"** — In Angular 19, it's developer preview. Safe for new apps, risky for migrations of large existing apps.

---

## Question 18: Component Lifecycle Hooks

### 🔹 What
Lifecycle hooks are methods that Angular calls at specific points in a component's life — from creation to destruction.

### 🔹 How — The Complete Lifecycle

```
 1. constructor()          → DI injection, NO Angular setup yet
 2. ngOnChanges()          → @Input values changed (first + subsequent)
 3. ngOnInit()             → Component initialized (called ONCE)
 4. ngDoCheck()            → Custom change detection
 5. ngAfterContentInit()   → Content (<ng-content>) projected
 6. ngAfterContentChecked()→ Content checked
 7. ngAfterViewInit()      → View (template) initialized
 8. ngAfterViewChecked()   → View checked
 9. ngOnDestroy()          → Cleanup before component is removed
```

### 🔹 The Hooks That Matter (90% of the time)

```typescript
@Component({ ... })
export class OrderDetailComponent implements OnInit, OnChanges, OnDestroy {
  @Input() orderId!: number;

  private destroy$ = new Subject<void>();

  // ❌ DON'T do this in constructor
  // constructor() { this.loadOrder(); } // @Input not available yet!

  // ✅ ngOnInit — component is fully initialized, inputs are set
  ngOnInit() {
    this.loadOrder(this.orderId);
    this.setupWebSocket();
  }

  // ✅ ngOnChanges — react to @Input changes
  ngOnChanges(changes: SimpleChanges) {
    if (changes['orderId'] && !changes['orderId'].firstChange) {
      this.loadOrder(changes['orderId'].currentValue);
    }
  }

  // ✅ ngOnDestroy — cleanup
  ngOnDestroy() {
    this.destroy$.next();
    this.destroy$.complete();
  }
}
```

### 🔹 Common Interview Traps

1. **"Use constructor for initialization"** — No. @Input values are NOT set in the constructor. Use `ngOnInit` for setup logic that needs inputs.
2. **"ngOnChanges runs for object mutations"** — No. It only runs when the @Input REFERENCE changes. `order.status = 'x'` won't trigger it. `order = {...order, status: 'x'}` will.
3. **"ngOnInit runs every time the component re-renders"** — No. `ngOnInit` runs ONCE. For re-render logic, use `ngOnChanges` or `ngDoCheck`.

---

## Question 19: ngOnInit vs Constructor

### 🔹 What

| | Constructor | ngOnInit |
|--|-------------|----------|
| Runs when | Class is instantiated by DI | After Angular sets @Input properties |
| @Input available | ❌ No | ✅ Yes |
| Angular APIs available | ❌ Limited | ✅ Full |
| Use for | DI injection, simple default assignments | API calls, subscriptions, initialization logic |
| Called | By JavaScript engine | By Angular framework |

### 🔹 Why This Distinction Matters

```typescript
@Component({ ... })
export class UserProfileComponent implements OnInit {
  @Input() userId!: number;

  constructor(private userService: UserService) {
    // ❌ this.userId is undefined here!
    // console.log(this.userId); → undefined
  }

  ngOnInit() {
    // ✅ this.userId is set by Angular
    console.log(this.userId); // → 42
    this.userService.getUser(this.userId).subscribe(...);
  }
}
```

### 🔹 Common Interview Traps

1. **"Constructor and ngOnInit are interchangeable"** — Never. Constructor is for DI. ngOnInit is for initialization logic.

---

## Question 20: ViewChild and ContentChild

### 🔹 What
- **`@ViewChild`** — Access a child component, element, or directive from the TEMPLATE (the component's own view).
- **`@ContentChild`** — Access projected content (content passed via `<ng-content>`).

### 🔹 How

```typescript
// ViewChild — accessing something in YOUR template
@Component({
  template: `
    <input #searchInput type="text" />
    <app-data-table [data]="filteredData" />
  `
})
export class SearchPageComponent implements AfterViewInit {
  @ViewChild('searchInput') searchInput!: ElementRef<HTMLInputElement>;
  @ViewChild(DataTableComponent) dataTable!: DataTableComponent;

  ngAfterViewInit() {
    this.searchInput.nativeElement.focus(); // Direct DOM access
    this.dataTable.refresh();              // Call child method
  }
}
```

```typescript
// ContentChild — accessing projected content
@Component({
  selector: 'app-card',
  template: `
    <div class="card">
      <div class="header"><ng-content select="[card-header]" /></div>
      <div class="body"><ng-content /></div>
    </div>
  `
})
export class CardComponent implements AfterContentInit {
  @ContentChild('customHeader') headerRef!: TemplateRef<any>;

  ngAfterContentInit() {
    // headerRef is available here — after content projection
  }
}

// Usage:
// <app-card>
//   <h3 card-header>Order #123</h3>
//   <p>Order details here...</p>
// </app-card>
```

### 🔹 Common Interview Traps

1. **"@ViewChild is available in ngOnInit"** — No. View queries are resolved after `ngAfterViewInit`. Use `{ static: true }` only if the element is always present (not inside `@if`).
2. **"@ViewChild and @ContentChild are the same"** — ViewChild accesses the component's OWN template. ContentChild accesses content passed INTO the component via `<ng-content>`.

---

## Question 21: TrackBy in Loops

### 🔹 What
When Angular re-renders a list, it needs to know which items are the same, which are new, and which were removed. `track` (in `@for`) or `trackBy` (in `*ngFor`) provides a unique identity for each item.

### 🔹 Why It's Critical

Without `track`, Angular destroys ALL DOM elements and recreates them — even if only one item changed. With `track`, Angular reuses existing DOM elements for items that didn't change.

### 🔹 How

```html
<!-- ✅ Angular 17+ new syntax — track is REQUIRED -->
@for (order of orders(); track order.id) {
  <app-order-row [order]="order" />
}

<!-- Old syntax (for reference) -->
<app-order-row *ngFor="let order of orders; trackBy: trackByFn" [order]="order" />
```

```typescript
// Old trackBy function style
trackByFn(index: number, order: Order): number {
  return order.id;
}
```

### 🔹 Performance Impact

```
 Without track:             With track:
 List changes from          List changes from
 [A, B, C] → [A, B, D]     [A, B, C] → [A, B, D]

 Destroy A DOM → Create A   Keep A DOM (reuse)
 Destroy B DOM → Create B   Keep B DOM (reuse)
 Destroy C DOM → Create D   Destroy C DOM → Create D

 3 destroys + 3 creates     1 destroy + 1 create
```

### 🔹 Common Interview Traps

1. **"Track by index is fine"** — No! Tracking by index means if you add an item at the beginning, EVERY element shifts index and Angular thinks they all changed. Track by a stable unique ID.
2. **"Track is optional in @for"** — No. In the new `@for` syntax, `track` is REQUIRED. It won't compile without it.

---

## Question 22: Structural vs Attribute Directives

### 🔹 What

| Type | What It Does | Example |
|------|-------------|---------|
| **Structural** | Changes the DOM STRUCTURE (adds/removes elements) | `@if`, `@for`, `*ngIf`, `*ngFor` |
| **Attribute** | Changes the APPEARANCE or BEHAVIOR of an element | `[ngClass]`, `[ngStyle]`, custom `[appHighlight]` |

### 🔹 How — Custom Attribute Directive

```typescript
@Directive({
  selector: '[appClickOutside]',
  standalone: true,
})
export class ClickOutsideDirective {
  @Output() appClickOutside = new EventEmitter<void>();

  private elementRef = inject(ElementRef);

  @HostListener('document:click', ['$event.target'])
  onClick(target: HTMLElement) {
    if (!this.elementRef.nativeElement.contains(target)) {
      this.appClickOutside.emit();
    }
  }
}

// Usage:
// <div class="dropdown" (appClickOutside)="closeDropdown()">...</div>
```

### 🔹 Common Interview Traps

1. **"You can have two structural directives on one element"** — No. You can't have `*ngIf` and `*ngFor` on the same element. Wrap one in an `<ng-container>`. With new syntax, nest `@if` inside `@for` naturally.
2. **"Directives and components are completely different"** — A component is a directive with a template. `@Component` extends `@Directive`.
