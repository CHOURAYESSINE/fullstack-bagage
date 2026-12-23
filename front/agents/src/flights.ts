import { Component, inject, signal } from '@angular/core';
import { FormsModule, NgForm } from '@angular/forms';
import { DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { Flight, errorText } from '../../shared/models';
import { Auth } from './auth';

@Component({ imports: [FormsModule, DatePipe], template: `
<div class="page-heading"><span class="eyebrow">PROGRAMME DES DÉPARTS</span><h1>Vols</h1><p class="muted">Départs prévus, du plus récent au plus ancien, avec leurs horaires locaux.</p></div>
@if(error()){<div class="alert" role="alert">{{error()}}</div>}
@if(message()){<div class="alert success" role="status">{{message()}}</div>}
<section class="panel">
  <form class="filters search-line" (ngSubmit)="search()">
    <div><label for="flight-search">Rechercher un vol</label><input id="flight-search" name="recherche" [(ngModel)]="recherche" maxlength="12" autocomplete="off" placeholder="Numéro ou code IATA"></div>
    <button class="btn" [disabled]="busy()">Rechercher</button>
  </form>
  @if(busy()){<p role="status">Chargement…</p>}
  <div class="table-wrap"><table><thead><tr><th>Vol</th><th>Origine</th><th>Destination</th><th>Départ prévu</th><th>État</th>@if(auth.has('Superviseur')){<th><span class="sr-only">Actions</span></th>}</tr></thead><tbody>
    @for(v of flights(); track v.id){<tr>
      <td><strong>{{v.numero}}</strong></td><td>{{v.origine}}</td><td>{{v.destination}}</td><td>{{v.departPrevu | date:'dd/MM/yyyy à HH:mm'}}</td>
      <td><span [class]="'badge ' + (v.annule ? 'perdu' : past(v) ? 'trie' : '')">{{v.annule ? 'Annulé' : past(v) ? 'Départ passé' : 'Ouvert'}}</span></td>
      @if(auth.has('Superviseur')){<td class="row-actions">
        @if(!v.annule){<button (click)="edit(v)" [attr.aria-label]="'Modifier le vol ' + v.numero">Modifier</button>}
        @if(v.annule){<button (click)="openTransfer(v)" [attr.aria-label]="'Réaffecter les bagages du vol ' + v.numero">Réaffecter les bagages</button>}
        <button (click)="cancel(v)" [disabled]="saving()" [attr.aria-label]="(v.annule ? 'Rétablir le vol ' : 'Annuler le vol ') + v.numero">{{v.annule ? 'Rétablir' : 'Annuler'}}</button>
      </td>}
    </tr>}
  </tbody></table></div>
  @if(!busy() && !flights().length){<p class="empty">Aucun vol trouvé.</p>}
  <div class="pagination"><span>Page {{page}} sur {{pages()}} · {{total()}} vol(s)</span><div><button class="btn ghost" [disabled]="page===1||busy()" (click)="go(-1)">Précédente</button><button class="btn ghost" [disabled]="page>=pages()||busy()" (click)="go(1)">Suivante</button></div></div>
</section>
@if(moving(); as source){<section class="panel form-panel" id="flight-transfer"><span class="eyebrow">VOL {{source.numero}} ANNULÉ</span><h2 class="section-title">Réaffecter les bagages</h2>
  @if(targets().length){<form class="stack" (ngSubmit)="transfer()">
    <div><label for="target-flight">Vol de remplacement · {{source.origine}} → {{source.destination}}</label><select id="target-flight" name="cible" [(ngModel)]="target" required><option value="" disabled>Sélectionner un vol</option>@for(v of targets(); track v.id){<option [value]="v.id">{{v.numero}} · {{v.departPrevu | date:'dd/MM/yyyy à HH:mm'}}</option>}</select></div>
    <p class="muted small">Tous les bagages non partis changent de vol. Un bagage déjà chargé repasse à « Trié ». Le changement est inscrit dans l’historique.</p>
    <div class="form-actions"><button class="btn" [disabled]="saving()||!target">Réaffecter les bagages</button><button type="button" class="btn ghost" (click)="moving.set(null)">Abandonner</button></div>
  </form>}@else{<p class="empty">Aucun vol ouvert de {{source.origine}} vers {{source.destination}}. Créez d’abord le vol de remplacement.</p><button type="button" class="btn ghost" (click)="moving.set(null)">Fermer</button>}
</section>}
@if(auth.has('Superviseur')){<section class="panel form-panel" id="flight-form"><span class="eyebrow">SUPERVISION</span><h2 class="section-title">{{editing() ? 'Modifier le vol' : 'Créer un vol'}}</h2>
  <form #f="ngForm" class="stack" (ngSubmit)="save(f)">
    <div class="grid2"><div><label for="flight-number">Numéro du vol</label><input id="flight-number" name="numero" [(ngModel)]="numero" maxlength="12" required placeholder="Ex. TU701"></div><div><label for="departure">Départ prévu (heure locale)</label><input id="departure" name="depart" [(ngModel)]="depart" type="datetime-local" required></div></div>
    <div class="grid2"><div><label for="origin">Origine · code IATA</label><input id="origin" name="origine" [(ngModel)]="origine" maxlength="3" pattern="[A-Za-z]{3}" required placeholder="SFA"></div><div><label for="destination">Destination · code IATA</label><input id="destination" name="destination" [(ngModel)]="destination" maxlength="3" pattern="[A-Za-z]{3}" required placeholder="TUN"></div></div>
    @if(formError()){<div class="alert" role="alert">{{formError()}}</div>}
    <div class="form-actions"><button class="btn" [disabled]="saving()||f.invalid">{{saving() ? 'Enregistrement…' : editing() ? 'Enregistrer les modifications' : 'Créer le vol'}}</button>@if(editing()){<button type="button" class="btn ghost" (click)="reset(f)">Abandonner</button>}</div>
  </form></section>}` })
export class FlightsPage {
  auth = inject(Auth); private http = inject(HttpClient);
  flights = signal<Flight[]>([]); total = signal(0); busy = signal(false); saving = signal(false);
  error = signal(''); formError = signal(''); message = signal(''); editing = signal<Flight | null>(null);
  moving = signal<Flight | null>(null); targets = signal<Flight[]>([]); target = '';
  recherche = ''; page = 1; numero = ''; origine = ''; destination = ''; depart = '';
  constructor() { void this.load(); }
  pages() { return Math.max(1, Math.ceil(this.total() / 100)); }
  past(v: Flight) { return Date.parse(v.departPrevu) <= Date.now(); }
  search() { this.page = 1; void this.load(); }
  go(delta: number) { this.page += delta; void this.load(); }
  async load() {
    this.busy.set(true); this.error.set('');
    let params = new HttpParams().set('page', this.page);
    if (this.recherche.trim()) params = params.set('recherche', this.recherche.trim());
    try {
      const r = await firstValueFrom(this.http.get<Flight[]>('/api/vols', { params, observe: 'response' }));
      this.flights.set(r.body!); this.total.set(Number(r.headers.get('X-Total-Count')));
    } catch (e) { this.error.set(errorText(e)); } finally { this.busy.set(false); }
  }
  edit(v: Flight) {
    const local = new Date(v.departPrevu); local.setMinutes(local.getMinutes() - local.getTimezoneOffset());
    this.editing.set(v); this.numero = v.numero; this.origine = v.origine; this.destination = v.destination;
    this.depart = local.toISOString().slice(0, 16); this.formError.set(''); this.message.set('');
    document.getElementById('flight-form')?.scrollIntoView({ block: 'center' });
  }
  reset(form: NgForm) { form.resetForm(); this.editing.set(null); this.formError.set(''); }
  async save(form: NgForm) {
    if (form.invalid || this.saving()) return;
    this.saving.set(true); this.formError.set(''); this.message.set('');
    const current = this.editing();
    const body = { numero: this.numero, origine: this.origine.toUpperCase(), destination: this.destination.toUpperCase(), departPrevu: new Date(this.depart).toISOString() };
    try {
      await firstValueFrom(current ? this.http.put(`/api/vols/${current.id}`, body) : this.http.post('/api/vols', body));
      this.reset(form); this.message.set(current ? 'Le vol a été modifié.' : 'Le vol a été créé.'); await this.load();
    } catch (e) { this.formError.set(errorText(e)); } finally { this.saving.set(false); }
  }
  /** Prépare la réaffectation : seuls les vols ouverts du même trajet sont proposés. */
  async openTransfer(v: Flight) {
    this.error.set(''); this.message.set(''); this.moving.set(null); this.target = '';
    try {
      const params = new HttpParams().set('ouverts', true).set('recherche', v.destination);
      const open = await firstValueFrom(this.http.get<Flight[]>('/api/vols', { params }));
      this.targets.set(open.filter(x => x.origine === v.origine && x.destination === v.destination)); this.moving.set(v);
    } catch (e) { this.error.set(errorText(e)); }
  }
  async transfer() {
    const source = this.moving();
    if (!source || !this.target || this.saving()) return;
    this.saving.set(true); this.error.set(''); this.message.set('');
    try {
      const r = await firstValueFrom(this.http.post<{ nombre: number; numeroVol: string }>(`/api/vols/${source.id}/reaffectation`, { volCible: this.target }));
      this.moving.set(null);
      this.message.set(r.nombre ? `${r.nombre} bagage(s) du vol ${source.numero} réaffecté(s) au vol ${r.numeroVol}.` : `Le vol ${source.numero} n’a aucun bagage à réaffecter.`);
    } catch (e) { this.error.set(errorText(e)); } finally { this.saving.set(false); }
  }
  async cancel(v: Flight) {
    if (this.saving()) return;
    this.moving.set(null);
    this.saving.set(true); this.error.set(''); this.message.set('');
    try {
      await firstValueFrom(this.http.patch(`/api/vols/${v.id}/annulation`, { annule: !v.annule }));
      await this.load(); this.message.set(v.annule ? `Le vol ${v.numero} est rétabli.` : `Le vol ${v.numero} est annulé. Il n’accepte plus de bagage.`);
    } catch (e) { this.error.set(errorText(e)); } finally { this.saving.set(false); }
  }
}
