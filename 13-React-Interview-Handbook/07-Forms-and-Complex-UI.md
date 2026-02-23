# React Interview Handbook — Part 7

# 7. Forms & Complex UI

> **What interviewers are actually testing:** Can you build real forms — not a single input demo? Do you understand controlled vs. uncontrolled, validation timing, multi-step flows, and how forms behave at scale?

---

## 7.1 Controlled vs. Uncontrolled — The Real Difference

### Controlled Components

React owns the state. Every keystroke updates state, which updates the input.

```jsx
const LoginForm = () => {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');

  return (
    <form onSubmit={handleSubmit}>
      <input
        value={email}           // React controls the value
        onChange={(e) => setEmail(e.target.value)}
      />
      <input
        type="password"
        value={password}
        onChange={(e) => setPassword(e.target.value)}
      />
      <button>Login</button>
    </form>
  );
};
```

**Use controlled when:**
- You need to validate on every keystroke
- You need to format input as the user types (e.g., phone number `(555) 123-4567`)
- You need to enable/disable the submit button based on input
- You need to synchronize the value with other components

### Uncontrolled Components

The DOM owns the state. React reads it only when needed (e.g., on submit).

```jsx
const QuickSearchForm = () => {
  const inputRef = useRef(null);

  const handleSubmit = (e) => {
    e.preventDefault();
    const value = inputRef.current.value; // Read from DOM
    performSearch(value);
  };

  return (
    <form onSubmit={handleSubmit}>
      <input ref={inputRef} defaultValue="" />
      <button>Search</button>
    </form>
  );
};
```

**Use uncontrolled when:**
- Performance matters more than real-time validation (1000 form fields)
- File inputs (`<input type="file" />` is always uncontrolled)
- You don't need the value until submit
- Integrating with third-party DOM libraries

### The Hybrid Approach — `defaultValue` + Ref

```jsx
// Editing an entity — pre-fill with server data, read on submit
const EditProfileForm = ({ user }) => {
  const formRef = useRef(null);

  const handleSubmit = (e) => {
    e.preventDefault();
    const formData = new FormData(formRef.current);
    const values = Object.fromEntries(formData);
    updateProfile(values);
  };

  return (
    <form ref={formRef} onSubmit={handleSubmit}>
      <input name="name" defaultValue={user.name} />
      <input name="email" defaultValue={user.email} />
      <textarea name="bio" defaultValue={user.bio} />
      <button>Save</button>
    </form>
  );
};
```

**Interview trap:** "What happens if you set `value` without `onChange`?" → React locks the input. The user cannot type because React keeps resetting the value to the controlled state. You'll get a React warning: "You provided a `value` prop without an `onChange` handler."

---

## 7.2 Real-World Form with Validation

```jsx
const useFormField = (initialValue, validators = []) => {
  const [value, setValue] = useState(initialValue);
  const [error, setError] = useState(null);
  const [touched, setTouched] = useState(false);

  const validate = (val) => {
    for (const validator of validators) {
      const errorMsg = validator(val);
      if (errorMsg) {
        setError(errorMsg);
        return false;
      }
    }
    setError(null);
    return true;
  };

  const handleChange = (e) => {
    const newValue = e.target.value;
    setValue(newValue);
    if (touched) validate(newValue); // Validate after first blur
  };

  const handleBlur = () => {
    setTouched(true);
    validate(value);
  };

  return {
    value,
    error: touched ? error : null, // Only show errors after first interaction
    onChange: handleChange,
    onBlur: handleBlur,
    validate: () => { setTouched(true); return validate(value); },
    reset: () => { setValue(initialValue); setError(null); setTouched(false); },
  };
};

// Validators
const required = (msg = 'Required') => (value) => !value?.trim() ? msg : null;
const minLength = (min) => (value) => value.length < min ? `Minimum ${min} characters` : null;
const isEmail = (value) =>
  !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value) ? 'Invalid email' : null;

// Usage
const RegistrationForm = () => {
  const name = useFormField('', [required(), minLength(2)]);
  const email = useFormField('', [required(), isEmail]);
  const password = useFormField('', [required(), minLength(8)]);

  const [submitting, setSubmitting] = useState(false);
  const [serverError, setServerError] = useState(null);

  const handleSubmit = async (e) => {
    e.preventDefault();
    setServerError(null);

    // Validate all fields
    const isValid = [name.validate(), email.validate(), password.validate()].every(Boolean);
    if (!isValid) return;

    setSubmitting(true);
    try {
      await userService.register({
        name: name.value,
        email: email.value,
        password: password.value,
      });
      // Success — redirect or show message
    } catch (err) {
      setServerError(err.message);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <form onSubmit={handleSubmit}>
      {serverError && <div className="error-banner">{serverError}</div>}

      <div className="field">
        <label>Name</label>
        <input value={name.value} onChange={name.onChange} onBlur={name.onBlur} />
        {name.error && <span className="field-error">{name.error}</span>}
      </div>

      <div className="field">
        <label>Email</label>
        <input type="email" value={email.value} onChange={email.onChange} onBlur={email.onBlur} />
        {email.error && <span className="field-error">{email.error}</span>}
      </div>

      <div className="field">
        <label>Password</label>
        <input type="password" value={password.value} onChange={password.onChange} onBlur={password.onBlur} />
        {password.error && <span className="field-error">{password.error}</span>}
      </div>

      <button disabled={submitting}>
        {submitting ? 'Registering...' : 'Register'}
      </button>
    </form>
  );
};
```

**Why validate on blur (not on every keystroke):** Showing errors while the user is still typing feels aggressive. Wait until they leave the field (blur), then validate. On subsequent changes (while `touched` is true), validate on change for immediate feedback.

---

## 7.3 Multi-Step Forms (Wizard Pattern)

```jsx
const MultiStepForm = () => {
  const [step, setStep] = useState(0);
  const [formData, setFormData] = useState({
    // Step 1: Personal Info
    name: '',
    email: '',
    // Step 2: Company Info
    company: '',
    role: '',
    // Step 3: Preferences
    theme: 'dark',
    notifications: true,
  });

  const updateFields = (fields) => {
    setFormData(prev => ({ ...prev, ...fields }));
  };

  const steps = [
    <PersonalInfoStep data={formData} onUpdate={updateFields} />,
    <CompanyInfoStep data={formData} onUpdate={updateFields} />,
    <PreferencesStep data={formData} onUpdate={updateFields} />,
  ];

  const handleNext = () => setStep(s => Math.min(s + 1, steps.length - 1));
  const handleBack = () => setStep(s => Math.max(s - 1, 0));
  const handleSubmit = () => submitForm(formData);

  const isLastStep = step === steps.length - 1;

  return (
    <div className="wizard">
      <StepIndicator currentStep={step} totalSteps={steps.length} />

      {steps[step]}

      <div className="wizard-nav">
        {step > 0 && <button onClick={handleBack}>Back</button>}
        {isLastStep
          ? <button onClick={handleSubmit}>Submit</button>
          : <button onClick={handleNext}>Next</button>
        }
      </div>
    </div>
  );
};

// Each step component receives and updates the shared form data
const PersonalInfoStep = ({ data, onUpdate }) => {
  return (
    <div>
      <input
        value={data.name}
        onChange={(e) => onUpdate({ name: e.target.value })}
        placeholder="Full Name"
      />
      <input
        value={data.email}
        onChange={(e) => onUpdate({ email: e.target.value })}
        placeholder="Email"
      />
    </div>
  );
};
```

**Key design decisions:**
- State lives in the parent, not per-step (so users can go back without losing data)
- Each step receives only `data` and `onUpdate` — easy to test independently
- Step components don't know about navigation — the parent controls flow

---

## 7.4 Dynamic Forms (Add/Remove Fields)

```jsx
const InvoiceForm = () => {
  const [lineItems, setLineItems] = useState([
    { id: crypto.randomUUID(), description: '', quantity: 1, price: 0 },
  ]);

  const addItem = () => {
    setLineItems(prev => [
      ...prev,
      { id: crypto.randomUUID(), description: '', quantity: 1, price: 0 },
    ]);
  };

  const removeItem = (id) => {
    setLineItems(prev => prev.filter(item => item.id !== id));
  };

  const updateItem = (id, field, value) => {
    setLineItems(prev =>
      prev.map(item =>
        item.id === id ? { ...item, [field]: value } : item
      )
    );
  };

  const total = lineItems.reduce(
    (sum, item) => sum + item.quantity * item.price, 0
  );

  return (
    <form>
      {lineItems.map((item) => (
        <div key={item.id} className="line-item">
          <input
            value={item.description}
            onChange={(e) => updateItem(item.id, 'description', e.target.value)}
            placeholder="Description"
          />
          <input
            type="number"
            value={item.quantity}
            onChange={(e) => updateItem(item.id, 'quantity', +e.target.value)}
          />
          <input
            type="number"
            value={item.price}
            onChange={(e) => updateItem(item.id, 'price', +e.target.value)}
          />
          <span>${(item.quantity * item.price).toFixed(2)}</span>
          <button type="button" onClick={() => removeItem(item.id)}>×</button>
        </div>
      ))}
      <button type="button" onClick={addItem}>+ Add Line Item</button>
      <div className="total">Total: ${total.toFixed(2)}</div>
    </form>
  );
};
```

**Critical detail:** Use `crypto.randomUUID()` (or `uuid`) for keys — never use the array index when items can be added/removed. Index-based keys cause state corruption when items are deleted from the middle.

---

## 7.5 Component Architecture and Folder Structure

### Real-World Project Structure

```
src/
├── api/
│   ├── client.js              # Axios instance + interceptors
│   └── services/
│       ├── userService.js
│       ├── orderService.js
│       └── productService.js
├── components/
│   ├── common/                # Shared, reusable components
│   │   ├── Button/
│   │   │   ├── Button.jsx
│   │   │   ├── Button.css
│   │   │   └── Button.test.jsx
│   │   ├── Modal/
│   │   ├── Table/
│   │   ├── ErrorBoundary/
│   │   └── Spinner/
│   └── features/              # Feature-specific components
│       ├── auth/
│       │   ├── LoginForm.jsx
│       │   └── ProtectedRoute.jsx
│       ├── dashboard/
│       │   ├── MetricsGrid.jsx
│       │   └── RevenueChart.jsx
│       └── users/
│           ├── UserTable.jsx
│           ├── UserForm.jsx
│           └── UserCard.jsx
├── hooks/
│   ├── useFetch.js
│   ├── useDebounce.js
│   ├── useLocalStorage.js
│   └── useAuth.js
├── pages/                     # Route-level components
│   ├── Dashboard.jsx
│   ├── UserManagement.jsx
│   ├── Settings.jsx
│   └── Login.jsx
├── store/                     # Redux slices
│   ├── index.js
│   ├── cartSlice.js
│   └── userSlice.js
├── context/
│   ├── ThemeContext.jsx
│   └── AuthContext.jsx
├── utils/
│   ├── formatters.js
│   ├── validators.js
│   └── constants.js
├── App.jsx
└── index.jsx
```

### Architecture Principles

| Principle | What It Means |
|---|---|
| **Colocation** | Keep related files together (component + styles + tests in same folder) |
| **Feature-based grouping** | Group by feature, not by type (don't put all CSS in one folder) |
| **Smart vs. Dumb components** | Page-level components manage state and data fetching; leaf components are presentational |
| **Single responsibility** | Each component does one thing. If it does more, extract a child or hook |
| **Flat imports** | Use barrel files (`index.js`) for clean imports: `import { Button } from 'components/common'` |

---

## Follow-Up Interview Questions

1. **"When would you use uncontrolled components?"**
   File inputs (always uncontrolled), performance-critical forms with many fields, quick prototypes, or when integrating with third-party libraries that manage their own DOM (like rich text editors). Also when you only need the value at submission time, not during typing.

2. **"How do you handle form validation timing — on change, on blur, or on submit?"**
   On blur for the first interaction (don't show errors while typing), then on change after the field has been touched (immediate feedback after the user knows there's an error). On submit as a final validation gate. This is the approach used by Formik and react-hook-form.

---

*Previous: [← Part 6 — Performance & Optimization](./06-Performance-and-Optimization.md)* | *Next: [Part 8 — Debugging & Real-World Problems →](./08-Debugging-and-Real-World-Problems.md)*
