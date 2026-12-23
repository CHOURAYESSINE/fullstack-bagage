import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Role, Flight } from '../../shared/models';
import { Auth, authInterceptor, PUBLIC_URL } from './auth';

@Component({ template: '' }) class Blank {}

/** Même configuration HTTP que l'application, avec un serveur simulé. */
export function configure(role?: Role, publicUrl = '') {
  TestBed.configureTestingModule({ providers: [
    provideRouter([{ path: '**', component: Blank }]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting(),
    { provide: PUBLIC_URL, useValue: publicUrl }
  ] });
  if (role) TestBed.inject(Auth).session.set({ accessToken: 'jeton-de-test', expiresAt: new Date(Date.now() + 3_600_000).toISOString(), role });
}
/** Laisse se terminer les réponses HTTP simulées. */
export const settle = () => new Promise(resolve => setTimeout(resolve));
export const flight = (over: Partial<Flight> = {}): Flight => ({ id: 'v1', numero: 'TU701', origine: 'SFA', destination: 'TUN', departPrevu: new Date(Date.now() + 86_400_000).toISOString(), annule: false, ...over });
