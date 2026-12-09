import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SwUpdate, VersionEvent } from '@angular/service-worker';
import { Subject } from 'rxjs';
import ngswConfig from '../../../../ngsw-config.json';
import { PwaStatusComponent } from '../../shared/layout/pwa-status/pwa-status.component';
import { TranslationService } from '../i18n/translation.service';
import { connectivityInterceptor } from './connectivity.interceptor';
import { ConnectivityService } from './connectivity.service';
import { BeforeInstallPromptEvent, InstallService } from './install.service';
import { PwaUpdateService } from './pwa-update.service';

class FakeSwUpdate {
  isEnabled = true;
  versionUpdates = new Subject<VersionEvent>();
  unrecoverable = new Subject<{ type: 'UNRECOVERABLE_STATE'; reason: string }>();
  checkForUpdate = vi.fn().mockResolvedValue(true);
  activateUpdate = vi.fn().mockResolvedValue(true);
}

function setOnline(value: boolean): void {
  Object.defineProperty(navigator, 'onLine', { configurable: true, get: () => value });
  window.dispatchEvent(new Event(value ? 'online' : 'offline'));
}

describe('PWA', () => {
  let sw: FakeSwUpdate;

  beforeEach(() => {
    sw = new FakeSwUpdate();
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([connectivityInterceptor])), provideHttpClientTesting(), provideRouter([]),
        { provide: SwUpdate, useValue: sw },
      ],
    });
  });

  afterEach(() => setOnline(true));

  it('offers a new version once it is downloaded and reloads only when asked', async () => {
    const updates = TestBed.inject(PwaUpdateService);
    const reload = vi.spyOn(updates, 'reload').mockImplementation(() => undefined);
    updates.start();
    expect(updates.updateReady()).toBe(false);
    sw.versionUpdates.next({ type: 'VERSION_DETECTED', version: { hash: 'b' } });
    expect(updates.updateReady()).toBe(false);
    sw.versionUpdates.next({ type: 'VERSION_READY', currentVersion: { hash: 'a' }, latestVersion: { hash: 'b' } });
    expect(updates.updateReady()).toBe(true);
    expect(reload).not.toHaveBeenCalled();

    await updates.activate();
    expect(sw.activateUpdate).toHaveBeenCalled();
    expect(reload).toHaveBeenCalledTimes(1);

    expect(await updates.check()).toBe(true);
    sw.unrecoverable.next({ type: 'UNRECOVERABLE_STATE', reason: 'evicted' });
    expect(updates.broken()).toBe(true);
  });

  it('shows the update, offline and install banners', async () => {
    const fixture = TestBed.createComponent(PwaStatusComponent);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).not.toContain('You are offline');

    setOnline(false);
    fixture.detectChanges();
    expect(element.textContent).toContain('You are offline');

    sw.versionUpdates.next({ type: 'VERSION_READY', currentVersion: { hash: 'a' }, latestVersion: { hash: 'b' } });
    fixture.detectChanges();
    expect(element.textContent).toContain('A new version of Vyapar is available.');

    const prompt = Object.assign(new Event('beforeinstallprompt', { cancelable: true }), {
      prompt: vi.fn().mockResolvedValue(undefined),
      userChoice: Promise.resolve({ outcome: 'accepted' as const }),
    }) as BeforeInstallPromptEvent;
    window.dispatchEvent(prompt);
    fixture.detectChanges();
    expect(prompt.defaultPrevented).toBe(true);
    const install = Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Install') as HTMLButtonElement;
    expect(install).toBeTruthy();

    setOnline(true);
    fixture.detectChanges();
    expect(element.textContent).not.toContain('You are offline');
    expect(element.textContent).toContain('Back online.');

    // The banners follow the chosen language.
    await TestBed.inject(TranslationService).use('hi');
    fixture.detectChanges();
    expect(element.textContent).toContain('व्यापार का नया संस्करण उपलब्ध है।');
    await TestBed.inject(TranslationService).use('en');
    fixture.destroy();
  });

  it('installs through the browser prompt and remembers a dismissal', async () => {
    const install = TestBed.inject(InstallService);
    const prompt = Object.assign(new Event('beforeinstallprompt', { cancelable: true }), {
      prompt: vi.fn().mockResolvedValue(undefined),
      userChoice: Promise.resolve({ outcome: 'accepted' as const }),
    }) as BeforeInstallPromptEvent;
    window.dispatchEvent(prompt);
    expect(install.canInstall()).toBe(true);
    expect(await install.install()).toBe(true);
    expect(prompt.prompt).toHaveBeenCalled();
    expect(install.canInstall()).toBe(false);

    window.dispatchEvent(new Event('appinstalled'));
    expect(install.installed()).toBe(true);

    install.dismiss();
    expect(localStorage.getItem('vyapar_install_dismissed')).toBe('1');
  });

  it('tracks connectivity from browser events and failed requests', () => {
    const connectivity = TestBed.inject(ConnectivityService);
    const http = TestBed.inject(HttpClient);
    const backend = TestBed.inject(HttpTestingController);
    expect(connectivity.online()).toBe(true);

    setOnline(false);
    expect(connectivity.online()).toBe(false);
    setOnline(true);
    expect(connectivity.online()).toBe(true);
    expect(connectivity.reconnected()).toBe(1);

    http.get('/api/v1/anything').subscribe({ error: () => undefined });
    backend.expectOne('/api/v1/anything').error(new ProgressEvent('error'), { status: 0 });
    expect(connectivity.online()).toBe(false);

    http.get('/api/v1/anything').subscribe();
    backend.expectOne('/api/v1/anything').flush({});
    expect(connectivity.online()).toBe(true);
    expect(connectivity.reconnected()).toBe(2);
    backend.verify();
  });

  it('caches the app shell but never API responses', () => {
    const config = ngswConfig as { dataGroups?: unknown[]; navigationUrls: string[]; assetGroups: { resources: { files: string[] } }[] };
    expect(config.dataGroups ?? []).toEqual([]);
    expect(config.navigationUrls).toContain('!/api/**');
    const files = config.assetGroups.flatMap((g) => g.resources.files);
    expect(files).toContain('/index.html');
    expect(files.some((f) => f.includes('/api'))).toBe(false);
  });
});
