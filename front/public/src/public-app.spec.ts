import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { errorText } from '../../shared/models';
import { PublicApp } from './public-app';

const code = 'C'.repeat(48);
const settle = () => new Promise(resolve => setTimeout(resolve));

describe('Suivi public', () => {
  beforeEach(() => {
    history.replaceState(null, '', '/');
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  });
  it('refuse un code incomplet sans appeler le serveur', async () => {
    const page = TestBed.createComponent(PublicApp).componentInstance;
    page.code = code.slice(1); await page.search();
    expect(page.error()).toContain('48 caractères');
    TestBed.inject(HttpTestingController).verify();
  });
  it('ouvre le suivi depuis le QR code puis efface le code de l’adresse', async () => {
    history.replaceState(null, '', '/#' + code);
    const fixture = TestBed.createComponent(PublicApp); fixture.detectChanges();
    TestBed.inject(HttpTestingController).expectOne('/api/track/' + code).flush({ trackingId: code, statut: 'trie', historique: [{ statut: 'enregistre', horodatage: '2026-12-22T10:00:00Z' }] });
    await settle(); fixture.detectChanges();
    expect(location.hash).toBe('');
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Trié');
  });
  it('donne un message clair pour chaque refus', () => {
    expect(errorText({ status: 0 })).toContain('indisponible');
    expect(errorText({ status: 404 })).toContain('Aucun résultat');
    expect(errorText({ status: 429 })).toContain('une minute');
    expect(errorText({ status: 409, error: { erreur: 'Texte du serveur' } })).toBe('Texte du serveur');
    expect(errorText({ status: 500 })).toContain('réessayer');
  });
});
