import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { FlightsPage } from './flights';
import { configure, flight, settle } from './testing';

const cancelled = flight({ id: 'v1', annule: true });

async function open(role: 'AgentTri' | 'Superviseur') {
  configure(role);
  const fixture = TestBed.createComponent(FlightsPage), server = TestBed.inject(HttpTestingController);
  server.expectOne(r => r.url === '/api/vols').flush([cancelled, flight({ id: 'v2', numero: 'TU702' })], { headers: { 'X-Total-Count': '2' } });
  await settle(); fixture.detectChanges();
  return { fixture, server, page: fixture.componentInstance, text: () => (fixture.nativeElement as HTMLElement).textContent! };
}

describe('Page des vols', () => {
  it('cache les actions aux autres rôles', async () => {
    const { text } = await open('AgentTri');
    expect(text()).toContain('TU702');
    for (const action of ['Modifier', 'Rétablir', 'Réaffecter', 'Créer un vol']) expect(text()).not.toContain(action);
  });
  it('propose la réaffectation pour un vol annulé, vers le même trajet', async () => {
    const { page, server, text, fixture } = await open('Superviseur');
    expect(text().match(/Réaffecter les bagages/g)).toHaveLength(1);
    void page.openTransfer(cancelled);
    const request = server.expectOne(r => r.url === '/api/vols');
    expect(request.request.params.get('ouverts')).toBe('true');
    request.flush([flight({ id: 'v2' }), flight({ id: 'v3', origine: 'MIR' }), flight({ id: 'v4', origine: 'TUN', destination: 'SFA' })]);
    await settle(); fixture.detectChanges();
    expect(page.targets().map(v => v.id)).toEqual(['v2']);
    expect(fixture.nativeElement.querySelector('#target-flight')).not.toBeNull();
  });
  it('envoie le vol choisi et annonce le nombre de bagages', async () => {
    const { page, server } = await open('Superviseur');
    page.moving.set(cancelled); page.target = 'v2';
    void page.transfer();
    const request = server.expectOne('/api/vols/v1/reaffectation');
    expect(request.request.body).toEqual({ volCible: 'v2' });
    request.flush({ nombre: 3, numeroVol: 'TU702' });
    await settle();
    expect(page.message()).toBe('3 bagage(s) du vol TU701 réaffecté(s) au vol TU702.');
    expect(page.moving()).toBeNull();
  });
});
