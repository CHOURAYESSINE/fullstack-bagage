import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { BagHistory } from './history';
import { configure, settle } from './testing';

const event = (over: object) => ({ id: 'h', ancienStatut: null, nouveauStatut: 'enregistre', horodatage: '2026-12-22T10:00:00Z', agentId: 'a', agentLogin: 'super.demo', anomalie: false, motif: null, ...over });

describe('Historique du bagage', () => {
  it('distingue une étape et un changement de vol', async () => {
    configure('Superviseur');
    const fixture = TestBed.createComponent(BagHistory);
    fixture.componentRef.setInput('bagId', 'b1'); fixture.detectChanges();
    TestBed.inject(HttpTestingController).expectOne('/api/bagages/b1/historique').flush([
      event({ id: '1' }), event({ id: '2', ancienStatut: 'enregistre', nouveauStatut: 'trie' }),
      event({ id: '3', ancienStatut: 'trie', nouveauStatut: 'trie', motif: 'Changement de vol : TU701 vers TU702' })]);
    await settle(); fixture.detectChanges();
    const lines = [...(fixture.nativeElement as HTMLElement).querySelectorAll('li strong')].map(x => x.textContent);
    expect(lines).toEqual(['Enregistré', 'Enregistré → Trié', 'Changement de vol · Trié']);
  });
  it('ignore une réponse arrivée après l’ouverture d’un autre bagage', async () => {
    configure('Superviseur');
    const fixture = TestBed.createComponent(BagHistory), server = TestBed.inject(HttpTestingController);
    fixture.componentRef.setInput('bagId', 'b1'); fixture.detectChanges();
    fixture.componentRef.setInput('bagId', 'b2'); fixture.detectChanges();
    server.expectOne('/api/bagages/b2/historique').flush([event({ id: 'du-b2' })]);
    server.expectOne('/api/bagages/b1/historique').flush([event({ id: 'du-b1' })]);
    await settle();
    expect(fixture.componentInstance.events().map(e => e.id)).toEqual(['du-b2']);
  });
});
