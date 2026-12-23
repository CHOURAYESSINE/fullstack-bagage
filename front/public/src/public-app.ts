import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { Tracking, statusLabels, errorText } from '../../shared/models';

@Component({ selector: 'app-root', imports: [FormsModule, DatePipe], templateUrl: './public-app.html', styleUrl: './public-app.css' })
export class PublicApp implements OnInit, OnDestroy {
  private http = inject(HttpClient);
  code = ''; result = signal<Tracking | null>(null); busy = signal(false); error = signal('');
  labels = statusLabels;
  private readonly fromLink = () => {
    // Le QR code du reçu ouvre « /#CODE ». Le fragment n'est jamais envoyé au serveur web ni écrit dans ses journaux.
    const code = location.hash.slice(1);
    if (!/^[A-Fa-f0-9]{48}$/.test(code)) return;
    history.replaceState(null, '', location.pathname);
    this.code = code; void this.search();
  };
  ngOnInit() { this.fromLink(); addEventListener('hashchange', this.fromLink); }
  ngOnDestroy() { removeEventListener('hashchange', this.fromLink); }
  async search() {
    if (this.busy()) return;
    this.error.set(''); this.result.set(null);
    const code = this.code.trim().toUpperCase();
    if (!/^[A-F0-9]{48}$/.test(code)) { this.error.set('Le code comporte 48 caractères, de 0 à 9 et de A à F. Recopiez le code remis à l’enregistrement.'); return; }
    this.busy.set(true);
    try { this.result.set(await firstValueFrom(this.http.get<Tracking>(`/api/track/${code}`))); }
    catch (e) { this.error.set(errorText(e)); }
    finally { this.busy.set(false); }
  }
}
