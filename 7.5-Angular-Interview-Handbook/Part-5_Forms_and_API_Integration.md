# Part 5 — Forms & API Integration

> **Rapid Fire Angular Interview Handbook — Fullstack Developer (2-3 YOE)**
> Angular 18/19 · Standalone · Signals · Modern Control Flow

---

## Question 37: Template-Driven vs Reactive Forms

### 🔹 What

| Aspect | Template-Driven | Reactive |
|--------|----------------|----------|
| Where logic lives | HTML template with `ngModel` | TypeScript class with FormControl/FormGroup |
| Async | Async (change detection dependent) | Synchronous by default |
| Testing | Hard (requires rendering component) | Easy (test TypeScript directly) |
| Complexity | Simple forms (login, search) | Complex forms (multi-step, dynamic fields, validation rules) |
| TypeScript typing | Untyped | Strongly typed (Angular 14+) |
| Recommended for | Quick prototyping | Production apps |

### 🔹 How — Reactive Form (Production Approach)

```typescript
import { ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';

@Component({
  standalone: true,
  imports: [ReactiveFormsModule],
  template: `
    <form [formGroup]="orderForm" (ngSubmit)="onSubmit()">
      <div>
        <label>Customer Name</label>
        <input formControlName="customerName" />
        @if (orderForm.controls.customerName.errors?.['required'] &&
             orderForm.controls.customerName.touched) {
          <span class="error">Name is required</span>
        }
      </div>

      <div>
        <label>Email</label>
        <input formControlName="email" type="email" />
        @if (orderForm.controls.email.errors?.['email']) {
          <span class="error">Invalid email format</span>
        }
      </div>

      <div>
        <label>Quantity</label>
        <input formControlName="quantity" type="number" />
        @if (orderForm.controls.quantity.errors?.['min']) {
          <span class="error">Minimum quantity is 1</span>
        }
      </div>

      <button type="submit" [disabled]="orderForm.invalid || isSubmitting()">
        {{ isSubmitting() ? 'Submitting...' : 'Place Order' }}
      </button>
    </form>
  `
})
export class OrderFormComponent {
  private fb = inject(FormBuilder);
  isSubmitting = signal(false);

  orderForm = this.fb.group({
    customerName: ['', [Validators.required, Validators.minLength(2)]],
    email: ['', [Validators.required, Validators.email]],
    quantity: [1, [Validators.required, Validators.min(1), Validators.max(999)]],
  });

  onSubmit() {
    if (this.orderForm.invalid) return;

    this.isSubmitting.set(true);
    const formValue = this.orderForm.getRawValue(); // Typed!
    // Submit to API...
  }
}
```

### 🔹 Common Interview Traps

1. **"Template-driven forms are deprecated"** — No. They still work. But reactive forms are recommended for production because of testability, TypeScript typing, and programmatic control.
2. **"formControlName and [(ngModel)] are interchangeable"** — No. Don't mix reactive forms with ngModel. They work differently. Use one approach per form.

---

## Question 38: FormControl, FormGroup, FormArray

### 🔹 What

| Concept | What It Represents | Example |
|---------|-------------------|---------|
| **FormControl** | A single input field | `name`, `email`, `quantity` |
| **FormGroup** | A group of controls (object) | `{ name, email, address: { street, city } }` |
| **FormArray** | A dynamic list of controls | Line items in an invoice, phone numbers |

### 🔹 How — FormArray (Dynamic Fields)

```typescript
@Component({
  template: `
    <form [formGroup]="invoiceForm">
      <h3>Invoice Line Items</h3>
      @for (item of lineItems.controls; track $index) {
        <div class="line-item" [formGroupName]="$index">
          <input formControlName="description" placeholder="Description" />
          <input formControlName="amount" type="number" placeholder="Amount" />
          <button type="button" (click)="removeLine($index)">✕</button>
        </div>
      }
      <button type="button" (click)="addLine()">+ Add Line Item</button>

      <p>Total: {{ calculateTotal() | currency }}</p>
    </form>
  `
})
export class InvoiceFormComponent {
  private fb = inject(FormBuilder);

  invoiceForm = this.fb.group({
    customerName: ['', Validators.required],
    lineItems: this.fb.array([this.createLineItem()]),
  });

  get lineItems() {
    return this.invoiceForm.controls.lineItems;
  }

  createLineItem() {
    return this.fb.group({
      description: ['', Validators.required],
      amount: [0, [Validators.required, Validators.min(0.01)]],
    });
  }

  addLine() {
    this.lineItems.push(this.createLineItem());
  }

  removeLine(index: number) {
    this.lineItems.removeAt(index);
  }

  calculateTotal(): number {
    return this.lineItems.controls
      .reduce((sum, ctrl) => sum + (ctrl.value.amount ?? 0), 0);
  }
}
```

### 🔹 Common Interview Traps

1. **"FormArray can only hold FormControls"** — No. FormArray can hold FormControls, FormGroups, or even nested FormArrays. Each line item above is a FormGroup.

---

## Question 39: Custom Validators

### 🔹 What
Validators that go beyond built-in `required`, `email`, `min`, `max`.

### 🔹 How

```typescript
// Synchronous custom validator
function noWhitespace(control: AbstractControl): ValidationErrors | null {
  const hasWhitespace = /\s/.test(control.value);
  return hasWhitespace ? { noWhitespace: true } : null;
}

// Cross-field validator (applied to FormGroup, not individual control)
function passwordsMatch(group: AbstractControl): ValidationErrors | null {
  const password = group.get('password')?.value;
  const confirm = group.get('confirmPassword')?.value;
  return password === confirm ? null : { passwordsMismatch: true };
}

// Usage
this.registrationForm = this.fb.group({
  username: ['', [Validators.required, noWhitespace]],
  passwords: this.fb.group({
    password: ['', [Validators.required, Validators.minLength(8)]],
    confirmPassword: ['', Validators.required],
  }, { validators: passwordsMatch }),
});
```

### 🔹 How — Async Validators

```typescript
// Check if username is already taken (hits API)
function usernameAvailable(userService: UserService): AsyncValidatorFn {
  return (control: AbstractControl): Observable<ValidationErrors | null> => {
    return userService.checkUsername(control.value).pipe(
      map(isTaken => isTaken ? { usernameTaken: true } : null),
      catchError(() => of(null)) // On error, allow the username
    );
  };
}

// Usage — async validators go in the 3rd argument
this.fb.control('', [Validators.required], [usernameAvailable(this.userService)])
```

### 🔹 Common Interview Traps

1. **"Async validators run on every keystroke"** — Yes by default, which hammers your API. Add `debounceTime` or set `updateOn: 'blur'` to avoid this.
2. **"Custom validators return true for valid"** — No. They return `null` for valid, and a `ValidationErrors` object for invalid. This is backwards from what most people expect.

---

## Question 40: HttpClient Internals

### 🔹 What
Angular's `HttpClient` is a **wrapper around `XMLHttpRequest`** (or `fetch` in newer versions) that returns Observables. It handles JSON serialization/deserialization, headers, interceptors, and error handling.

### 🔹 How

```typescript
@Injectable({ providedIn: 'root' })
export class OrderService {
  private http = inject(HttpClient);
  private baseUrl = '/api/orders';

  getAll(): Observable<Order[]> {
    return this.http.get<Order[]>(this.baseUrl);
  }

  getById(id: number): Observable<Order> {
    return this.http.get<Order>(`${this.baseUrl}/${id}`);
  }

  create(order: CreateOrderRequest): Observable<Order> {
    return this.http.post<Order>(this.baseUrl, order);
  }

  update(id: number, order: UpdateOrderRequest): Observable<Order> {
    return this.http.put<Order>(`${this.baseUrl}/${id}`, order);
  }

  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
}
```

### 🔹 Key Properties
- **Cold Observable** — HTTP request is NOT sent until `.subscribe()` or `| async` is used.
- **Auto-completes** — The Observable completes after the response. No need to unsubscribe from single HTTP calls.
- **JSON by default** — Automatically parses JSON responses.

### 🔹 Common Interview Traps

1. **"HttpClient returns Promises"** — No, it returns Observables. You CAN convert with `firstValueFrom()`, but Observables are the default.
2. **"You must unsubscribe from HTTP calls"** — Not strictly required (they auto-complete). But if the component is destroyed before the response arrives, the callback still runs. Using `takeUntilDestroyed()` or `async` pipe is cleaner.
3. **"The request fires when you call http.get()"** — No. The request fires only when someone subscribes. If nobody subscribes, NO request is made.

---

## Question 41: Interceptors

### 🔹 What
Interceptors are middleware for HTTP calls. They intercept every outgoing request and incoming response — add auth headers, handle errors, show loading spinners, log requests.

### 🔹 How — Functional Interceptors (Angular 15+)

```typescript
// auth.interceptor.ts
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthState);
  const token = auth.currentUser()?.token;

  if (token) {
    const cloned = req.clone({
      setHeaders: { Authorization: `Bearer ${token}` }
    });
    return next(cloned);
  }

  return next(req);
};

// error.interceptor.ts
export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const router = inject(Router);

  return next(req).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401) {
        router.navigate(['/login']);
      }
      if (error.status === 0) {
        console.error('Network error — is the server running?');
      }
      return throwError(() => error);
    })
  );
};

// loading.interceptor.ts
export const loadingInterceptor: HttpInterceptorFn = (req, next) => {
  const loading = inject(LoadingService);
  loading.show();

  return next(req).pipe(
    finalize(() => loading.hide())
  );
};
```

```typescript
// Register interceptors at bootstrap
bootstrapApplication(AppComponent, {
  providers: [
    provideHttpClient(
      withInterceptors([authInterceptor, errorInterceptor, loadingInterceptor])
    ),
  ]
});
```

### 🔹 Common Interview Traps

1. **"Interceptors modify the original request"** — No. Requests are immutable. You must `req.clone()` with modifications.
2. **"Class-based interceptors are recommended"** — Functional interceptors with `inject()` are the modern approach. Class-based (`implements HttpInterceptor`) still works but is legacy.
3. **"Interceptors run in random order"** — No. They run in the order they're listed in `withInterceptors([])`. Order matters for auth → error → loading.

---

## Question 42: Handling Loading State

### 🔹 How — Signal-Based Loading Pattern

```typescript
@Component({
  template: `
    @if (isLoading()) {
      <app-loading-spinner />
    } @else if (error()) {
      <div class="error">
        <p>{{ error() }}</p>
        <button (click)="loadOrders()">Retry</button>
      </div>
    } @else {
      @for (order of orders(); track order.id) {
        <app-order-card [order]="order" />
      } @empty {
        <p>No orders found.</p>
      }
    }
  `
})
export class OrderListComponent implements OnInit {
  private orderService = inject(OrderService);

  orders = signal<Order[]>([]);
  isLoading = signal(false);
  error = signal<string | null>(null);

  ngOnInit() {
    this.loadOrders();
  }

  loadOrders() {
    this.isLoading.set(true);
    this.error.set(null);

    this.orderService.getAll().pipe(
      finalize(() => this.isLoading.set(false))
    ).subscribe({
      next: orders => this.orders.set(orders),
      error: err => this.error.set(err.message ?? 'Failed to load orders'),
    });
  }
}
```

### 🔹 Common Interview Traps

1. **"Set isLoading in subscribe next/error"** — Use `finalize()` instead. It runs on both success AND error, and even on unsubscribe. Putting `isLoading = false` in `next` and `error` separately is error-prone — miss one path and the spinner never stops.

---

## Question 43: Error Handling & Retry

### 🔹 How — Retry with RxJS

```typescript
// Retry pattern with backoff
this.orderService.getAll().pipe(
  retry({
    count: 3,
    delay: (error, retryCount) => {
      console.warn(`Retry ${retryCount}/3 after error:`, error.message);
      return timer(retryCount * 1000); // 1s, 2s, 3s backoff
    }
  }),
  catchError(err => {
    this.error.set('Failed after 3 retries');
    return of([]); // Return empty array as fallback
  })
).subscribe(orders => this.orders.set(orders));
```

### 🔹 Common Interview Traps

1. **"retry() retries immediately"** — Default retry is immediate. Use the `delay` option for backoff.
2. **"catchError must rethrow"** — No. You can return a default value (`of([])`) to recover from errors gracefully. Only rethrow (`throwError`) if you want the error to propagate.
