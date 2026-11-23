import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Translator } from '@core/i18n/translator';
import { Home } from './home';

describe('Home', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [Home],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
  });

  it('offers a search box and says that search is not live yet', async () => {
    const fixture = TestBed.createComponent(Home);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('input[type="search"]')).not.toBeNull();

    element.querySelector('form')?.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    expect(element.textContent).toContain('notes API is still being built');
  });

  it('re-renders in the other language', async () => {
    const fixture = TestBed.createComponent(Home);
    await fixture.whenStable();
    const input = (fixture.nativeElement as HTMLElement).querySelector('input[type="search"]');

    expect(input?.getAttribute('placeholder')).toBe('Search your notes…');

    TestBed.inject(Translator).use('zh');
    await fixture.whenStable();

    expect(input?.getAttribute('placeholder')).toBe('搜索笔记…');
  });
});
