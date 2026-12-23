import { Component, inject, signal } from '@angular/core';
import { FormsModule, NgForm } from '@angular/forms';
import { HttpClient, HttpParams } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { Agent, Role, roleLabels, errorText } from '../../shared/models';
import { Auth } from './auth';

const rule = '12 caractères minimum, avec majuscule, minuscule et chiffre.';

@Component({ imports: [FormsModule], template: `
<div class="page-heading"><span class="eyebrow">ADMINISTRATION SYSTÈME</span><h1>Comptes & rôles</h1><p class="muted">Attribuez à chaque membre de l’équipe les accès nécessaires à sa mission.</p></div>
@if(error()){<div class="alert" role="alert">{{error()}}</div>}
<section class="panel">
  <form class="filters search-line" (ngSubmit)="search()">
    <div><label for="user-search">Rechercher un compte</label><input id="user-search" name="recherche" [(ngModel)]="recherche" maxlength="120" autocomplete="off" placeholder="Identifiant"></div>
    <button class="btn" [disabled]="busy()">Rechercher</button>
  </form>
  @if(busy()){<p role="status">Chargement…</p>}
  <div class="table-wrap"><table><thead><tr><th>Identifiant</th><th>Rôle</th><th>État</th><th><span class="sr-only">Actions</span></th></tr></thead><tbody>
    @for(user of users(); track user.id){<tr><td><strong>{{user.login}}</strong></td><td>{{labels[user.role]}}</td><td><span [class]="'badge ' + (user.actif ? '' : 'perdu')">{{user.actif ? 'Actif' : 'Désactivé'}}</span></td>
      <td>@if(self(user)){<span class="muted small">Votre compte</span>}@else{<button (click)="select(user)" [attr.aria-label]="'Gérer le compte ' + user.login">Gérer →</button>}</td></tr>}
  </tbody></table></div>
  @if(!busy() && !users().length){<p class="empty">Aucun compte trouvé.</p>}
  <div class="pagination"><span>Page {{page}} sur {{pages()}} · {{total()}} compte(s)</span><div><button class="btn ghost" [disabled]="page===1||busy()" (click)="go(-1)">Précédente</button><button class="btn ghost" [disabled]="page>=pages()||busy()" (click)="go(1)">Suivante</button></div></div>
</section>
@if(selected(); as user){<section class="panel form-panel" aria-label="Gestion du compte" id="user-detail"><div class="topline"><h2>{{user.login}}</h2><button class="btn ghost" (click)="selected.set(null)">Fermer</button></div>
  <p class="muted small">Toute modification ferme immédiatement les sessions ouvertes de ce compte.</p>
  @if(editError()){<div class="alert" role="alert">{{editError()}}</div>}
  @if(editMessage()){<div class="alert success" role="status">{{editMessage()}}</div>}
  <form class="filters search-line" (ngSubmit)="update({ role: editRole })"><div><label for="edit-role">Rôle</label><select id="edit-role" name="role" [(ngModel)]="editRole">@for(r of roles; track r){<option [value]="r">{{labels[r]}}</option>}</select></div><button class="btn" [disabled]="saving()||editRole===user.role">Changer le rôle</button></form>
  <form #p="ngForm" class="filters search-line" (ngSubmit)="resetPassword(p)"><div><label for="edit-password">Nouveau mot de passe</label><input id="edit-password" name="password" type="password" [(ngModel)]="newPassword" minlength="12" maxlength="256" autocomplete="new-password" required></div><button class="btn" [disabled]="saving()||p.invalid">Réinitialiser</button></form>
  <p class="muted small">${rule}</p>
  <button class="btn secondary" [disabled]="saving()" (click)="update({ actif: !user.actif })">{{user.actif ? 'Désactiver le compte' : 'Réactiver le compte'}}</button>
</section>}
<section class="panel form-panel"><h2>Créer un compte</h2><form #f="ngForm" class="stack" (ngSubmit)="create(f)">
  <div class="grid2"><div><label for="new-login">Identifiant du compte</label><input id="new-login" name="login" [(ngModel)]="login" maxlength="120" autocomplete="off" required></div><div><label for="new-role">Rôle</label><select id="new-role" name="role" [(ngModel)]="role" required>@for(r of roles; track r){<option [value]="r">{{labels[r]}}</option>}</select></div></div>
  <div><label for="new-password">Mot de passe initial</label><input id="new-password" name="password" type="password" [(ngModel)]="password" minlength="12" maxlength="256" autocomplete="new-password" required><small class="muted">${rule}</small></div>
  <p class="muted small">Le compte Administrateur gère les utilisateurs. Les opérations sur les vols et bagages nécessitent un compte métier distinct.</p>
  @if(message()){<div class="alert success" role="status">{{message()}}</div>}
  <button class="btn" [disabled]="saving()||f.invalid">{{saving() ? 'Création…' : 'Créer le compte'}}</button>
</form></section>` })
export class UsersPage {
  private http = inject(HttpClient); private auth = inject(Auth);
  users = signal<Agent[]>([]); total = signal(0); selected = signal<Agent | null>(null);
  busy = signal(false); saving = signal(false); error = signal(''); message = signal(''); editError = signal(''); editMessage = signal('');
  labels = roleLabels; roles = Object.keys(roleLabels) as Role[];
  recherche = ''; page = 1; login = ''; password = ''; role: Role = 'AgentEnregistrement'; editRole: Role = 'AgentEnregistrement'; newPassword = '';
  constructor() { void this.load(); }
  pages() { return Math.max(1, Math.ceil(this.total() / 100)); }
  self(user: Agent) { return user.login === this.auth.loginName().toLowerCase(); }
  search() { this.page = 1; void this.load(); }
  go(delta: number) { this.page += delta; void this.load(); }
  select(user: Agent) { this.selected.set(user); this.editRole = user.role; this.newPassword = ''; this.editError.set(''); this.editMessage.set(''); }
  async load() {
    this.busy.set(true); this.error.set('');
    let params = new HttpParams().set('page', this.page);
    if (this.recherche.trim()) params = params.set('recherche', this.recherche.trim());
    try {
      const r = await firstValueFrom(this.http.get<Agent[]>('/api/users', { params, observe: 'response' }));
      this.users.set(r.body!); this.total.set(Number(r.headers.get('X-Total-Count')));
    } catch (e) { this.error.set(errorText(e)); } finally { this.busy.set(false); }
  }
  private async change(action: (user: Agent) => Promise<string>) {
    const user = this.selected();
    if (!user || this.saving()) return;
    this.saving.set(true); this.editError.set(''); this.editMessage.set('');
    try { this.editMessage.set(await action(user)); } catch (e) { this.editError.set(errorText(e)); } finally { this.saving.set(false); }
  }
  update(body: { role?: Role; actif?: boolean }) {
    return this.change(async user => {
      const fresh = await firstValueFrom(this.http.patch<Agent>(`/api/users/${user.id}`, body));
      this.selected.set(fresh); this.editRole = fresh.role; await this.load();
      return body.role ? 'Le rôle a été changé.' : fresh.actif ? 'Le compte est réactivé.' : 'Le compte est désactivé.';
    });
  }
  resetPassword(form: NgForm) {
    if (form.invalid) return;
    return this.change(async user => {
      await firstValueFrom(this.http.put(`/api/users/${user.id}/mot-de-passe`, { password: this.newPassword }));
      form.resetForm(); return 'Mot de passe réinitialisé. Transmettez-le par un canal privé.';
    });
  }
  async create(form: NgForm) {
    if (form.invalid || this.saving()) return;
    this.saving.set(true); this.error.set(''); this.message.set('');
    try {
      await firstValueFrom(this.http.post('/api/users', { login: this.login, password: this.password, role: this.role }));
      form.resetForm({ role: 'AgentEnregistrement' }); this.password = '';
      this.message.set('Compte créé. Transmettez les identifiants par un canal privé.'); await this.load();
    } catch (e) { this.error.set(errorText(e)); } finally { this.saving.set(false); }
  }
}

@Component({ imports: [FormsModule], template: `
<div class="page-heading"><span class="eyebrow">VOTRE ACCÈS</span><h1>Mon compte</h1><p class="muted">Compte {{auth.loginName()}}. Remplacez le mot de passe reçu à la création du compte.</p></div>
<section class="panel form-panel"><h2>Changer mon mot de passe</h2><form #f="ngForm" class="stack" (ngSubmit)="save(f)">
  <div><label for="old-password">Mot de passe actuel</label><input id="old-password" name="ancien" type="password" [(ngModel)]="ancien" maxlength="256" autocomplete="current-password" required></div>
  <div class="grid2"><div><label for="own-password">Nouveau mot de passe</label><input id="own-password" name="nouveau" type="password" [(ngModel)]="nouveau" minlength="12" maxlength="256" autocomplete="new-password" required></div><div><label for="own-password-2">Confirmation</label><input id="own-password-2" name="confirmation" type="password" [(ngModel)]="confirmation" maxlength="256" autocomplete="new-password" required></div></div>
  <p class="muted small">${rule} Vous devrez ensuite vous reconnecter.</p>
  @if(error()){<div class="alert" role="alert">{{error()}}</div>}
  <button class="btn" [disabled]="saving()||f.invalid">{{saving() ? 'Enregistrement…' : 'Changer le mot de passe'}}</button>
</form></section>` })
export class AccountPage {
  auth = inject(Auth); private http = inject(HttpClient); saving = signal(false); error = signal('');
  ancien = ''; nouveau = ''; confirmation = '';
  async save(form: NgForm) {
    if (form.invalid || this.saving()) return;
    if (this.nouveau !== this.confirmation) { this.error.set('La confirmation ne correspond pas au nouveau mot de passe.'); return; }
    this.saving.set(true); this.error.set('');
    try {
      await firstValueFrom(this.http.put('/api/auth/mot-de-passe', { ancien: this.ancien, nouveau: this.nouveau }));
      this.auth.logout('Mot de passe changé. Reconnectez-vous avec le nouveau.');
    } catch (e) { this.error.set(errorText(e)); } finally { this.saving.set(false); }
  }
}
