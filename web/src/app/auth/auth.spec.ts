import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { AuthService, roleGuard } from './auth';

describe('AuthService and roleGuard', () => {
  let auth: AuthService;
  let http: HttpTestingController;
  let router: Router;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
  });

  afterEach(() => http.verify());

  function signInAs(role: 'Claimant' | 'Officer' | 'Manager') {
    auth.signIn('user-1').subscribe();
    http.expectOne('/api/auth/dev-login').flush({
      token: 'token-1',
      user: { id: 'user-1', displayName: 'Test', role, marketCode: role === 'Officer' ? 'MKT-A' : null },
    });
  }

  function guard(...roles: ('Claimant' | 'Officer' | 'Manager')[]) {
    return TestBed.runInInjectionContext(() =>
      roleGuard(...roles)({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
    );
  }

  it('keeps the session in sessionStorage and clears it on sign-out', () => {
    signInAs('Claimant');
    expect(auth.token()).toBe('token-1');
    expect(sessionStorage.getItem('claims-platform.session')).toContain('token-1');

    auth.signOut();
    expect(auth.user()).toBeNull();
    expect(sessionStorage.getItem('claims-platform.session')).toBeNull();
  });

  it('sends a signed-out user to sign-in', () => {
    expect(router.serializeUrl(guard('Claimant') as UrlTree)).toBe('/sign-in');
  });

  it('lets the right role through and sends the wrong role to its own home', () => {
    signInAs('Officer');
    expect(guard('Officer', 'Manager')).toBe(true);
    expect(router.serializeUrl(guard('Claimant') as UrlTree)).toBe('/queue');
  });
});
