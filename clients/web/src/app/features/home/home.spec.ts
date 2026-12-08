import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Translator } from '@core/i18n/translator';
import { Home } from './home';

const EMPTY_PAGE = { items: [], page: 1, pageSize: 12, totalCount: 0, totalPages: 0 };

describe('Home', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [Home],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  it('loads the public notebooks and offers only that tab to a guest', async () => {
    const fixture = TestBed.createComponent(Home);
    const element = fixture.nativeElement as HTMLElement;

    http
      .expectOne((request) => request.url === '/api/notebooks/public')
      .flush({
        ...EMPTY_PAGE,
        items: [
          {
            id: '1',
            ownerUserName: 'ada',
            ownerDisplayName: 'Ada',
            slug: 'ideas',
            title: 'Ideas',
            visibility: 'public',
            updatedAtUtc: '2026-01-01T00:00:00Z',
          },
        ],
        totalCount: 1,
        totalPages: 1,
      });
    await fixture.whenStable();

    expect(element.querySelector('input[type="search"]')).not.toBeNull();
    expect(element.querySelectorAll('[role="tab"]').length).toBe(1);
    expect(element.textContent).toContain('Ideas');
  });

  it('re-renders in the other language', async () => {
    const fixture = TestBed.createComponent(Home);
    http.expectOne((request) => request.url === '/api/notebooks/public').flush(EMPTY_PAGE);
    await fixture.whenStable();
    const input = (fixture.nativeElement as HTMLElement).querySelector('input[type="search"]');

    expect(input?.getAttribute('placeholder')).toBe('Search your notes…');

    TestBed.inject(Translator).use('zh');
    await fixture.whenStable();

    expect(input?.getAttribute('placeholder')).toBe('搜索笔记…');
  });
});
