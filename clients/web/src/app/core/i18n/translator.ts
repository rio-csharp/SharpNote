import { Service, signal } from '@angular/core';

export type Locale = 'en' | 'zh';

const MESSAGES = {
  'header.signIn': { zh: '登录', en: 'Sign in' },
  'header.signUp': { zh: '注册', en: 'Sign up' },
  'header.signOut': { zh: '退出', en: 'Sign out' },
  'header.theme': { zh: '深色模式', en: 'Dark mode' },
  'header.language': { zh: '语言', en: 'Language' },
  'language.switch': { zh: 'English', en: '中文' },

  'home.searchPlaceholder': { zh: '搜索笔记…', en: 'Search your notes…' },
  'home.searchClear': { zh: '清除搜索', en: 'Clear search' },
  'home.searchUnavailable': {
    zh: '搜索还没接上后端：笔记接口还在开发中。',
    en: 'Search is not wired up yet — the notes API is still being built.',
  },

  'login.title': { zh: '登录', en: 'Sign in' },
  'login.identifier': { zh: '用户名或邮箱', en: 'Username or email' },
  'login.password': { zh: '密码', en: 'Password' },
  'login.submit': { zh: '登录', en: 'Sign in' },
  'login.submitting': { zh: '登录中…', en: 'Signing in…' },
  'login.toRegister': { zh: '注册', en: 'Sign up' },
  'login.identifierRequired': { zh: '请输入用户名或邮箱', en: 'Enter your username or email' },
  'login.passwordRequired': { zh: '请输入密码', en: 'Enter your password' },

  'register.title': { zh: '创建账号', en: 'Create account' },
  'register.email': { zh: '邮箱', en: 'Email' },
  'register.userName': { zh: '用户名', en: 'Username' },
  'register.displayName': { zh: '显示名称', en: 'Display name' },
  'register.password': { zh: '密码', en: 'Password' },
  'register.submit': { zh: '注册', en: 'Create account' },
  'register.submitting': { zh: '注册中…', en: 'Creating…' },
  'register.toLogin': { zh: '登录', en: 'Sign in' },
  'register.emailRequired': { zh: '请输入邮箱', en: 'Enter your email' },
  'register.emailInvalid': { zh: '邮箱格式不正确', en: 'That email address looks wrong' },
  'register.emailTooLong': {
    zh: '邮箱最多 {max} 个字符',
    en: 'Email must be at most {max} characters',
  },
  'register.userNameRequired': { zh: '请输入用户名', en: 'Enter a username' },
  'register.userNameTooLong': {
    zh: '用户名最多 {max} 个字符',
    en: 'Username must be at most {max} characters',
  },
  'register.displayNameRequired': { zh: '请输入显示名称', en: 'Enter a display name' },
  'register.displayNameTooLong': {
    zh: '显示名称最多 {max} 个字符',
    en: 'Display name must be at most {max} characters',
  },
  'register.passwordRequired': { zh: '请输入密码', en: 'Enter a password' },
  'register.passwordTooShort': {
    zh: '密码至少 {min} 个字符',
    en: 'Password must be at least {min} characters',
  },

  'error.checkField': { zh: '请检查这项内容。', en: 'Check this field.' },

  'problem.unknown': {
    zh: '发生了未知错误，请稍后重试。',
    en: 'Something went wrong. Please try again.',
  },
  'problem.network': {
    zh: '无法连接后端服务，请确认它正在运行。',
    en: 'Cannot reach the server. Is it running?',
  },
  'problem.httpStatus': {
    zh: '请求失败（HTTP {status}）。',
    en: 'Request failed (HTTP {status}).',
  },
  'problem.trace': { zh: '参考编号 {trace}', en: 'Reference {trace}' },
  'problem.invalidCredentials': {
    zh: '用户名/邮箱或密码不正确。',
    en: 'That username or password is incorrect.',
  },
  'problem.registrationDisabled': {
    zh: '当前未开放注册，请联系管理员。',
    en: 'Registration is closed. Please ask an administrator.',
  },
  'problem.emailTaken': { zh: '这个邮箱已经注册过了。', en: 'That email is already registered.' },
  'problem.userNameTaken': { zh: '这个用户名已经被占用。', en: 'That username is taken.' },
  'problem.userNotFound': {
    zh: '账号已不存在，请重新注册。',
    en: 'That account no longer exists.',
  },
  'problem.invalidRequest': { zh: '请求格式不正确。', en: 'That request was not valid.' },
  'problem.forbidden': { zh: '没有权限执行这个操作。', en: 'You are not allowed to do that.' },
  'problem.notFound': { zh: '找不到请求的内容。', en: 'That was not found.' },
  'problem.conflict': {
    zh: '数据和服务器上的状态冲突，请刷新后再试。',
    en: 'That conflicts with the current state. Refresh and try again.',
  },
  'problem.validation': {
    zh: '提交的内容不符合要求，请检查后重试。',
    en: 'Some fields are invalid. Please check and try again.',
  },
  'problem.tooManyRequests': {
    zh: '操作太频繁了，请稍等一分钟再试。',
    en: 'Too many attempts. Please wait a minute and try again.',
  },
  'problem.sessionExpired': {
    zh: '登录状态已过期，请重新登录。',
    en: 'Your session expired. Please sign in again.',
  },
  'problem.signInRequired': { zh: '请先登录。', en: 'Please sign in first.' },
  'problem.invalidSession': {
    zh: '登录状态无效，请重新登录。',
    en: 'Your session is not valid. Please sign in again.',
  },
} as const;

export type MessageKey = keyof typeof MESSAGES;

const STORAGE_KEY = 'sharpnote.locale';

function storedLocale(): Locale {
  let value: string | null;

  try {
    value = localStorage.getItem(STORAGE_KEY);
  } catch {
    return 'en';
  }

  return value === 'zh' ? 'zh' : 'en';
}

function rememberLocale(locale: Locale): void {
  try {
    localStorage.setItem(STORAGE_KEY, locale);
  } catch {
    // Storage can be blocked (private mode, denied cookies, full quota); the signal already
    // holds the choice for this session, so the language keeps working without it.
  }
}

@Service()
export class Translator {
  private readonly localeState = signal<Locale>(storedLocale());

  readonly locale = this.localeState.asReadonly();

  constructor() {
    this.applyDocumentLanguage(this.localeState());
  }

  use(locale: Locale): void {
    this.localeState.set(locale);
    // Applied before the write so a blocked storage cannot leave the DOM behind the signal.
    this.applyDocumentLanguage(locale);
    rememberLocale(locale);
  }

  toggle(): void {
    this.use(this.localeState() === 'zh' ? 'en' : 'zh');
  }

  t(key: MessageKey, params?: Record<string, string | number>): string {
    const text: string = MESSAGES[key][this.localeState()];

    if (!params) {
      return text;
    }

    return Object.entries(params).reduce(
      (result, [name, value]) => result.replaceAll(`{${name}}`, String(value)),
      text,
    );
  }

  private applyDocumentLanguage(locale: Locale): void {
    document.documentElement.lang = locale;
  }
}
