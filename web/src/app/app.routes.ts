import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';
import { AuthService, homeFor, roleGuard } from './auth/auth';
import { AssignedPage, MyClaimsPage, QueuePage } from './pages/claim-lists';
import { ClaimDetailPage } from './pages/claim-detail';
import { ClaimSearchPage } from './pages/claim-search';
import { DashboardPage } from './pages/dashboard';
import { SignInPage } from './pages/sign-in';
import { SubmitClaimPage } from './pages/submit-claim';

export const routes: Routes = [
  { path: 'sign-in', component: SignInPage, title: 'Sign in' },
  { path: 'my-claims', component: MyClaimsPage, canActivate: [roleGuard('Claimant')], title: 'My claims' },
  { path: 'claims/new', component: SubmitClaimPage, canActivate: [roleGuard('Claimant')], title: 'Report a claim' },
  { path: 'queue', component: QueuePage, canActivate: [roleGuard('Officer')], title: 'Queue' },
  { path: 'assigned', component: AssignedPage, canActivate: [roleGuard('Officer')], title: 'Assigned to me' },
  { path: 'claims', component: ClaimSearchPage, canActivate: [roleGuard('Manager')], title: 'All claims' },
  {
    path: 'claims/:id',
    component: ClaimDetailPage,
    canActivate: [roleGuard('Claimant', 'Officer', 'Manager')],
    title: 'Claim',
  },
  { path: 'dashboard', component: DashboardPage, canActivate: [roleGuard('Officer', 'Manager')], title: 'Dashboard' },
  {
    // Start page: the signed-in user's home, or sign-in.
    path: '**',
    canActivate: [
      () => {
        const user = inject(AuthService).user();
        return inject(Router).parseUrl(user ? homeFor(user.role) : '/sign-in');
      },
    ],
    children: [],
  },
];
