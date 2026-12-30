import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { I18nService } from './core/i18n/i18n.service';
import { HubConnectionStatus, StreamHubService } from './core/services/stream-hub.service';

describe('App', () => {
  const hubStub = {
    connectionState: signal<HubConnectionStatus>('disconnected'),
    connect: () => {},
  };

  beforeEach(async () => {
    localStorage.removeItem('streamclip.lang');
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter([]),
        { provide: StreamHubService, useValue: hubStub },
      ],
    }).compileComponents();
  });

  it('should create the app', () => {
    const fixture = TestBed.createComponent(App);
    const app = fixture.componentInstance;
    expect(app).toBeTruthy();
  });

  it('should render brand logo, Myanmar labels by default, and switch to English', async () => {
    const fixture = TestBed.createComponent(App);
    const i18n = TestBed.inject(I18nService);
    fixture.detectChanges();
    await fixture.whenStable();

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('.brand')?.textContent).toContain('StreamClip Hub');
    expect(compiled.querySelector('img.brand-logo')?.getAttribute('src')).toBe('favicon.svg');
    expect(compiled.querySelector('.badge')?.textContent).toContain('ချိတ်ဆက်မှုပြတ်နေသည်');

    let navTexts = Array.from(compiled.querySelectorAll('nav a')).map((a) => a.textContent?.trim());
    expect(navTexts).toEqual(['Streamer ပင်မ', 'Editor တန်းစီ', 'Mod အမြန်ဖြတ်']);

    i18n.setLang('en');
    fixture.detectChanges();
    await fixture.whenStable();

    navTexts = Array.from(compiled.querySelectorAll('nav a')).map((a) => a.textContent?.trim());
    expect(navTexts).toEqual(['Streamer Portal', 'Editor Queue', 'Mod Remote']);
    expect(compiled.querySelector('.badge')?.textContent).toContain('Live Sync: Offline');
  });

  it('should open and close the System Guide modal in Myanmar and English', async () => {
    const fixture = TestBed.createComponent(App);
    const i18n = TestBed.inject(I18nService);
    fixture.detectChanges();
    await fixture.whenStable();

    const compiled = fixture.nativeElement as HTMLElement;
    const guideBtn = compiled.querySelector('button.guide-trigger') as HTMLButtonElement;
    expect(guideBtn.textContent).toContain('အသုံးပြုပုံ');

    guideBtn.click();
    fixture.detectChanges();
    await fixture.whenStable();

    expect(compiled.querySelector('.guide-dialog')?.textContent).toContain('စနစ်အကျဉ်းချုပ်နှင့် အသုံးပြုပုံ အဆင့်ဆင့်');

    i18n.setLang('en');
    fixture.detectChanges();
    await fixture.whenStable();

    expect(compiled.querySelector('.guide-dialog')?.textContent).toContain('System Overview & Step-by-Step Guide');

    const closeBtn = compiled.querySelector('.guide-dialog button') as HTMLButtonElement;
    closeBtn.click();
    fixture.detectChanges();
    await fixture.whenStable();

    expect(compiled.querySelector('.guide-dialog')).toBeNull();
  });
});
