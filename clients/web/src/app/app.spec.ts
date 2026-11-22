import { TestBed } from '@angular/core/testing';

import { App } from './app';

it('renders the title', async () => {
  const fixture = TestBed.createComponent(App);
  await fixture.whenStable();

  expect((fixture.nativeElement as HTMLElement).textContent).toContain('SharpNote');
});
