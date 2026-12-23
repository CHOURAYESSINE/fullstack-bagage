import { HttpClient } from '@angular/common/http';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { Auth, rolesGuard, sessionGuard } from './auth';
import { configure, settle } from './testing';

const state = {} as RouterStateSnapshot;
const route = (...roles: string[]) => ({ data: { roles } }) as unknown as ActivatedRouteSnapshot;

describe('Session et droits', () => {
  it('redirige vers la connexion sans session', () => {
    configure();
    expect(String(TestBed.runInInjectionContext(() => sessionGuard(route(), state)))).toBe('/connexion');
  });
  it('considère une session expirée comme absente', () => {
    configure('Superviseur');
    const auth = TestBed.inject(Auth);
    expect(auth.has('Superviseur')).toBe(true);
    auth.session.update(s => ({ ...s!, expiresAt: new Date(Date.now() - 1000).toISOString() }));
    expect(auth.has('Superviseur')).toBe(false);
    expect(auth.token()).toBeNull();
  });
  it('réserve les pages aux rôles prévus', () => {
    configure('AgentTri');
    expect(TestBed.runInInjectionContext(() => rolesGuard(route('AgentTri', 'Superviseur'), state))).toBe(true);
    expect(String(TestBed.runInInjectionContext(() => rolesGuard(route('Administrateur'), state)))).toBe('/');
  });
  it('joint le jeton aux routes privées seulement', () => {
    configure('AgentTri');
    const http = TestBed.inject(HttpClient), server = TestBed.inject(HttpTestingController);
    for (const url of ['/api/vols', '/api/auth/login', 'https://ailleurs.example/api/vols']) http.get(url).subscribe();
    expect(server.expectOne('/api/vols').request.headers.get('Authorization')).toBe('Bearer jeton-de-test');
    expect(server.expectOne('/api/auth/login').request.headers.has('Authorization')).toBe(false);
    expect(server.expectOne('https://ailleurs.example/api/vols').request.headers.has('Authorization')).toBe(false);
  });
  it('ferme la session quand le serveur refuse le jeton', async () => {
    configure('AgentTri');
    const auth = TestBed.inject(Auth);
    TestBed.inject(HttpClient).get('/api/vols').subscribe({ error: () => {} });
    TestBed.inject(HttpTestingController).expectOne('/api/vols').flush({}, { status: 401, statusText: 'Unauthorized' });
    await settle();
    expect(auth.session()).toBeNull();
    expect(auth.notice()).toContain('reconnecter');
  });
});
