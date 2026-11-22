import { Component, signal } from '@angular/core';

@Component({
  selector: 'app-root',
  template: `
    <h1>SharpNote</h1>
    <p>The counter is a signal: {{ count() }}</p>
    <button type="button" (click)="increment()">Add one</button>
  `,
})
export class App {
  readonly count = signal(0);

  increment(): void {
    this.count.update((value) => value + 1);
  }
}
