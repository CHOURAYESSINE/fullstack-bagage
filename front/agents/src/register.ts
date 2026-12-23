import { Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule, NgForm } from '@angular/forms';
import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import qrcode from 'qrcode-generator';
import { Flight, Bag, errorText } from '../../shared/models';
import { PUBLIC_URL } from './auth';
import { BagHistory } from './history';

/** Reçu remis au passager. Il ne porte ni le nom du passager ni l'identifiant interne du bagage. */
@Component({ selector: 'bag-receipt', imports: [DatePipe], template: `
<section class="panel receipt" aria-live="polite">
  <div class="topline"><h2>{{title()}}</h2><button class="btn secondary no-print" (click)="print()">Imprimer le reçu</button></div>
  <div class="receipt-body"><img [src]="qr()" alt="QR code du suivi de ce bagage" width="170" height="170">
    <div><p>Vol <strong>{{bag().numeroVol}}</strong> · {{bag().poidsKg}} kg<br>Enregistré le {{bag().creeLe | date:'dd/MM/yyyy à HH:mm'}}</p>
      <p>Code de suivi :</p><p class="mono receipt-code">{{bag().trackingId}}</p>
      <p class="muted small">Scannez le QR code@if(site){ ou ouvrez {{site}}} pour suivre le bagage. Conservez ce code à l’abri des regards.</p></div></div>
</section>` })
export class BagReceipt {
  bag = input.required<Bag>(); title = input('Reçu de bagage'); site = inject(PUBLIC_URL);
  qr = computed(() => {
    const code = qrcode(0, 'M');
    code.addData(this.site ? `${this.site}/#${this.bag().trackingId}` : this.bag().trackingId); code.make();
    return 'data:image/svg+xml;base64,' + btoa(code.createSvgTag({ cellSize: 4, margin: 16, scalable: true }));
  });
  print() { window.print(); }
}

@Component({ imports: [FormsModule, DatePipe, BagHistory, BagReceipt], template: `
<div class="page-heading"><span class="eyebrow">COMPTOIR D’ENREGISTREMENT</span><h1>Enregistrer un bagage</h1><p class="muted">Rattachez le bagage à son vol et remettez le reçu de suivi au passager.</p></div>
<section class="panel form-panel no-print"><form #f="ngForm" class="stack" (ngSubmit)="create(f)">
  <div><label for="bag-flight">Vol de départ</label><select id="bag-flight" name="vol" [(ngModel)]="volId" required><option value="" disabled>Sélectionner un vol</option>@for(v of flights(); track v.id){<option [value]="v.id">{{v.numero}} · {{v.origine}} → {{v.destination}} · {{v.departPrevu | date:'dd/MM HH:mm'}}</option>}</select>@if(!flights().length){<small class="muted">Aucun vol ouvert. Contactez votre superviseur.</small>}</div>
  <div class="grid2"><div><label for="passenger">Nom du passager</label><input id="passenger" name="passager" [(ngModel)]="nom" maxlength="150" autocomplete="off" required></div><div><label for="weight">Poids (kg)</label><input id="weight" name="poids" [(ngModel)]="poids" type="number" min="0.01" max="100" step="0.01" required></div></div>
  <p class="muted small">L’identité du passager reste privée : elle n’apparaît ni sur le reçu ni dans le suivi public.</p>
  <button class="btn" [disabled]="saving()||f.invalid||!flights().length">{{saving() ? 'Enregistrement…' : 'Enregistrer le bagage'}}</button></form>
  @if(error()){<div class="alert" role="alert">{{error()}}</div>}</section>
@if(created(); as bag){<bag-receipt [bag]="bag" title="Bagage enregistré" />}
<section class="panel form-panel no-print"><h2>Retrouver un bagage</h2><form (ngSubmit)="find()" class="stack"><div><label for="bag-code">Code de suivi du reçu</label><input id="bag-code" name="code" [(ngModel)]="code" maxlength="60" autocomplete="off" spellcheck="false" required></div><button class="btn secondary">Afficher le reçu et l’historique</button></form>
  @if(findError()){<div class="alert" role="alert">{{findError()}}</div>}</section>
@if(found(); as bag){<bag-receipt [bag]="bag" /><bag-history class="no-print" [bagId]="bag.id" />}` })
export class RegisterPage {
  private http = inject(HttpClient);
  flights = signal<Flight[]>([]); created = signal<Bag | null>(null); found = signal<Bag | null>(null);
  saving = signal(false); error = signal(''); findError = signal(''); volId = ''; nom = ''; poids: number | null = null; code = '';
  constructor() { void this.load(); }
  async load() { try { this.flights.set(await firstValueFrom(this.http.get<Flight[]>('/api/vols?ouverts=true'))); } catch (e) { this.error.set(errorText(e)); } }
  async find() {
    const code = this.code.trim(); this.findError.set(''); this.found.set(null);
    if (!/^[A-Fa-f0-9]{48}$/.test(code)) { this.findError.set('Le code comporte 48 caractères, de 0 à 9 et de A à F.'); return; }
    // Un seul reçu à l'écran, donc un seul reçu à l'impression.
    this.created.set(null);
    try { this.found.set(await firstValueFrom(this.http.get<Bag>(`/api/bagages/code/${code}`))); } catch (e) { this.findError.set(errorText(e)); }
  }
  async create(form: NgForm) {
    if (form.invalid || this.saving()) return;
    this.saving.set(true); this.error.set(''); this.created.set(null); this.found.set(null);
    try {
      this.created.set(await firstValueFrom(this.http.post<Bag>('/api/bagages', { volId: this.volId, nomPassager: this.nom, poidsKg: this.poids })));
      this.nom = ''; this.poids = null; form.form.markAsPristine();
    } catch (e) { this.error.set(errorText(e)); await this.load(); } finally { this.saving.set(false); }
  }
}
