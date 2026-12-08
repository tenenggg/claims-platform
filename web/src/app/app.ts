import { Component, computed, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './auth/auth';

interface NavLink {
  path: string;
  label: string;
}

// The shell: a header with the links for the signed-in user's role.
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <header>
      <a class="brand" routerLink="/">claims-platform</a>
      <nav>
        @for (link of links(); track link.path) {
          <a [routerLink]="link.path" routerLinkActive="active">{{ link.label }}</a>
        }
      </nav>
      @if (auth.user(); as user) {
        <div class="who">
          {{ user.displayName }} <small>{{ user.role }}{{ user.marketCode ? ' · ' + user.marketCode : '' }}</small>
          <button type="button" class="link" (click)="signOut()">Sign out</button>
        </div>
      }
    </header>
    <main>
      <router-outlet />
    </main>
  `,
})
export class App {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly links = computed<NavLink[]>(() => {
    switch (this.auth.user()?.role) {
      case 'Claimant':
        return [
          { path: '/my-claims', label: 'My claims' },
          { path: '/claims/new', label: 'Report a claim' },
        ];
      case 'Officer':
        return [
          { path: '/queue', label: 'Queue' },
          { path: '/assigned', label: 'Assigned to me' },
          { path: '/dashboard', label: 'My market' },
        ];
      case 'Manager':
        return [
          { path: '/dashboard', label: 'Dashboard' },
          { path: '/claims', label: 'All claims' },
        ];
      default:
        return [];
    }
  });

  protected signOut() {
    this.auth.signOut();
    void this.router.navigate(['/sign-in']);
  }
}
