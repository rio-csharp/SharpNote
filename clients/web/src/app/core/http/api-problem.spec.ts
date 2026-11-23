import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Translator } from '../i18n/translator';
import { describeProblem } from './api-problem';

function problem(status: number, body: unknown): HttpErrorResponse {
  return new HttpErrorResponse({ status, error: body });
}

describe('describeProblem', () => {
  let i18n: Translator;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
    i18n = TestBed.inject(Translator);
  });

  it('translates a backend error code', () => {
    const described = describeProblem(problem(409, { code: 'email_already_registered' }), i18n);

    expect(described).toEqual({ message: 'That email is already registered.', trace: null });
  });

  it('prefers the code over the english detail the server sends', () => {
    const body = { code: 'invalid_credentials', detail: 'The credentials are not valid.' };

    expect(describeProblem(problem(401, body), i18n).message).toBe(
      'That username or password is incorrect.',
    );
  });

  it('shows the server detail when the code is unknown', () => {
    const body = { code: 'some_new_rule', detail: 'Notes are read-only right now.' };

    expect(describeProblem(problem(400, body), i18n).message).toBe(
      'Notes are read-only right now.',
    );
  });

  it('falls back to the status when there is no detail either', () => {
    expect(describeProblem(problem(418, null), i18n).message).toBe('Request failed (HTTP 418).');
  });

  it('reports a network failure as such', () => {
    expect(describeProblem(problem(0, null), i18n).message).toBe(
      'Cannot reach the server. Is it running?',
    );
  });

  it('reports a non-http failure as unknown', () => {
    expect(describeProblem(new Error('boom'), i18n).message).toBe(
      'Something went wrong. Please try again.',
    );
  });

  it('surfaces the trace id of a server error', () => {
    const body = { code: 'unexpected_error', traceId: '0HN7:00000002' };

    expect(describeProblem(problem(500, body), i18n)).toEqual({
      message: 'Something went wrong. Please try again.',
      trace: '0HN7:00000002',
    });
  });

  it('hides the trace id of a client error', () => {
    const body = { code: 'user_name_taken', traceId: '0HN7:00000003' };

    expect(describeProblem(problem(409, body), i18n).trace).toBeNull();
  });
});
