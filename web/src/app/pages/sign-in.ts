import { Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ApiService } from '../api/api.service';
import { Role, UserSummary } from '../api/models';
import { AuthService, homeFor } from '../auth/auth';
import { describeError } from '../shared/format';

// Local development sign-in: pick a seeded user. There are no passwords.
@Component({
  selector: 'app-sign-in',
  template: `
    <h1>Sign in</h1>
    <p class="hint">Local development only: choose a seeded user to act as.</p>
    @if (error()) {
      <p class="error">{{ error() }}</p>
    }
    @for (group of groups(); track group.role) {
      <section class="card">
        <h2>{{ group.title }}</h2>
        <div class="user-list">
          @for (user of group.users; track user.id) {
            <button type="button" (click)="signIn(user)" [disabled]="busy()">
              {{ user.displayName }}
              @if (user.marketCode) {
                <small>{{ user.marketCode }}</small>
              }
            </button>
          }
        </div>
      </section>
    }
  `,
})
export class SignInPage {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  private readonly users = signal<UserSummary[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly groups = computed(() =>
    (
      [
        ['Claimant', 'Claimants'],
        ['Officer', 'Claims officers'],
        ['Manager', 'Managers'],
      ] as [Role, string][]
    ).map(([role, title]) => ({ role, title, users: this.users().filter((u) => u.role === role) })),
  );

  constructor() {
    this.api.devUsers().subscribe({
      next: (users) => this.users.set(users),
      error: (e) => this.error.set(describeError(e).message),
    });
  }

  protected signIn(user: UserSummary) {
    this.busy.set(true);
    this.auth.signIn(user.id).subscribe({
      next: (response) => void this.router.navigateByUrl(homeFor(response.user.role)),
      error: (e) => {
        this.busy.set(false);
        this.error.set(describeError(e).message);
      },
    });
  }
}
