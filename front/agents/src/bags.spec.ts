import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Bag } from '../../shared/models';
import { BagsPage } from './bags';
import { configure, settle } from './testing';

const bag: Bag = { id: 'b1', trackingId: 'A'.repeat(48), volId: 'v1', numeroVol: 'TU701', statut: 'trie', poidsKg: 12, creeLe: '2026-12-22T10:00:00Z', nomPassager: 'Passager Fictif' };

async function open(role: 'AgentTri' | 'Superviseur') {
  configure(role);
  const fixture = TestBed.createComponent(BagsPage), server = TestBed.inject(HttpTestingController);
  server.expectOne('/api/vols').flush([]);
  await settle();
  server.expectOne(r => r.url === '/api/bagages').flush([role === 'Superviseur' ? bag : { ...bag, nomPassager: null }], { headers: { 'X-Total-Count': '51' } });
  await settle(); fixture.detectChanges();
  return { fixture, server, page: fixture.componentInstance, text: () => (fixture.nativeElement as HTMLElement).textContent! };
}

describe('Page des bagages', () => {
  it('limite l’agent de tri au parcours normal', async () => {
    const { page } = await open('AgentTri');
    expect(page.allowed('enregistre')).toEqual(['trie', 'perdu']);
    expect(page.allowed('en_vol')).toEqual(['livre', 'perdu']);
    expect(page.allowed('livre')).toEqual(['perdu']);
    expect(page.allowed('perdu')).toEqual([]);
  });
  it('demande un motif au superviseur hors parcours normal', async () => {
    const { page } = await open('Superviseur');
    page.nextStatus = 'livre'; expect(page.isAbnormal('trie')).toBe(true);
    page.nextStatus = 'charge'; expect(page.isAbnormal('trie')).toBe(false);
  });
  it('affiche le nom du passager au superviseur seulement', async () => {
    expect((await open('Superviseur')).text()).toContain('Passager Fictif');
    TestBed.resetTestingModule();
    const tri = await open('AgentTri');
    expect(tri.text()).not.toContain('Passager');
  });
  it('calcule les pages avec le total donné par le serveur', async () => {
    const { page, text } = await open('AgentTri');
    expect(page.pages()).toBe(2);
    expect(text()).toContain('51 bagage(s)');
  });
  it('affiche le refus du serveur et recharge le bagage', async () => {
    const { page, server } = await open('AgentTri');
    page.select(bag); page.nextStatus = 'charge';
    void page.update();
    server.expectOne('/api/bagages/b1/statut').flush({ erreur: 'Le vol de ce bagage est annulé : chargement impossible.' }, { status: 409, statusText: 'Conflict' });
    await settle();
    server.expectOne(r => r.url === '/api/bagages').flush([bag], { headers: { 'X-Total-Count': '1' } });
    await settle();
    expect(page.updateError()).toContain('annulé');
    expect(page.saving()).toBe(false);
  });
});
