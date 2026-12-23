import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Bag } from '../../shared/models';
import { BagReceipt, RegisterPage } from './register';
import { configure, settle } from './testing';

const bag: Bag = { id: 'interne-1', trackingId: 'B'.repeat(48), volId: 'v1', numeroVol: 'TU701', statut: 'enregistre', poidsKg: 12, creeLe: '2026-12-22T10:00:00Z', nomPassager: 'Passager Fictif' };

describe('Enregistrement et reçu', () => {
  it('n’imprime ni le nom du passager ni l’identifiant interne', async () => {
    configure('AgentEnregistrement', 'https://localhost:14443');
    const fixture = TestBed.createComponent(BagReceipt);
    fixture.componentRef.setInput('bag', bag); fixture.detectChanges();
    const html = (fixture.nativeElement as HTMLElement).innerHTML;
    expect(html).toContain(bag.trackingId);
    expect(html).toContain('data:image/svg+xml;base64,');
    expect(html).not.toContain('Passager Fictif');
    expect(html).not.toContain('interne-1');
  });
  it('refuse un code mal formé sans appeler le serveur', async () => {
    configure('AgentEnregistrement');
    const page = TestBed.createComponent(RegisterPage).componentInstance, server = TestBed.inject(HttpTestingController);
    server.expectOne('/api/vols?ouverts=true').flush([]);
    page.code = 'ABC'; await page.find();
    expect(page.findError()).toContain('48 caractères');
    server.verify();
  });
  it('remplace le reçu créé par le reçu retrouvé', async () => {
    configure('AgentEnregistrement');
    const page = TestBed.createComponent(RegisterPage).componentInstance, server = TestBed.inject(HttpTestingController);
    server.expectOne('/api/vols?ouverts=true').flush([]);
    page.created.set(bag); page.code = ` ${bag.trackingId} `;
    void page.find();
    server.expectOne(`/api/bagages/code/${bag.trackingId}`).flush(bag);
    await settle();
    expect(page.created()).toBeNull();
    expect(page.found()).toEqual(bag);
  });
});
