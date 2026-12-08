import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, tap, throwError } from 'rxjs';
import { ApiService } from '../api/api.service';
import { Role, UserSummary } from '../api/models';

const STORAGE_KEY = 'claims-platform.session';

interface Session {
  token: string;
  user: UserSummary;
}

// The signed-in dev user. The session lives in sessionStorage, so it ends when the tab closes.
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(ApiService);
  private readonly session = signal<Session | null>(readSession());

  readonly user = computed(() => this.session()?.user ?? null);
  readonly token = computed(() => this.session()?.token ?? null);

  signIn(userId: string) {
    return this.api.devLogin(userId).pipe(
      tap((response) => {
        const session = { token: response.token, user: response.user };
        sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session));
        this.session.set(session);
      }),
    );
  }

  signOut() {
    sessionStorage.removeItem(STORAGE_KEY);
    this.session.set(null);
  }

  hasRole(...roles: Role[]) {
    const user = this.user();
    return user !== null && roles.includes(user.role);
  }
}

// Where each role starts after signing in.
export function homeFor(role: Role): string {
  switch (role) {
    case 'Claimant':
      return '/my-claims';
    case 'Officer':
      return '/queue';
    case 'Manager':
      return '/dashboard';
  }
}

function readSession(): Session | null {
  try {
    const raw = sessionStorage.getItem(STORAGE_KEY);
    return raw ? (JSON.parse(raw) as Session) : null;
  } catch {
    return null;
  }
}

// Adds the bearer token to API calls. A 401 means the token is gone or expired: sign out and go to sign-in.
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const token = auth.token();
  const authorized = token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;
  return next(authorized).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401 && token) {
        auth.signOut();
        void router.navigate(['/sign-in']);
      }
      return throwError(() => error);
    }),
  );
};

// Lets a route through only for the given roles. Not signed in goes to sign-in; a wrong role goes to that role's home.
export function roleGuard(...roles: Role[]): CanActivateFn {
  return () => {
    const auth = inject(AuthService);
    const router = inject(Router);
    const user = auth.user();
    if (!user) {
      return router.parseUrl('/sign-in');
    }
    return roles.includes(user.role) ? true : router.parseUrl(homeFor(user.role));
  };
}
