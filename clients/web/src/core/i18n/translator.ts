import { useCallback } from 'react';
import { create } from 'zustand';

export type Locale = 'en' | 'zh';

const MESSAGES = {
  'header.signIn': { zh: '登录', en: 'Sign in' },
  'header.signUp': { zh: '注册', en: 'Sign up' },
  'header.signOut': { zh: '退出', en: 'Sign out' },
  'header.account': { zh: '账号', en: 'Account' },
  'header.theme': { zh: '深色模式', en: 'Dark mode' },
  'header.language': { zh: '语言', en: 'Language' },
  'language.switch': { zh: 'English', en: '中文' },

  'home.searchPlaceholder': { zh: '搜索笔记…', en: 'Search your notes…' },
  'home.searchClear': { zh: '清除搜索', en: 'Clear search' },

  'notebooks.tabPublic': { zh: '公开', en: 'Public' },
  'notebooks.tabShared': { zh: '与我共享', en: 'Shared with me' },
  'notebooks.emptyShared': {
    zh: '你还没有已接受的分享。',
    en: 'You haven’t accepted any notebook invitations yet.',
  },
  'notebooks.pendingInvitations': { zh: '待接受的分享', en: 'Pending invitations' },
  'notebooks.acceptInvitation': { zh: '接受', en: 'Accept' },
  'notebooks.acceptingInvitation': { zh: '正在接受…', en: 'Accepting…' },
  'notebooks.menu': { zh: '更多操作', en: 'More actions' },
  'notebooks.noDescription': { zh: '暂无描述', en: 'No description' },
  'notebooks.roleRead': { zh: '只读', en: 'Read' },
  'notebooks.roleWrite': { zh: '可编辑', en: 'Write' },
  'notebooks.roleManage': { zh: '可管理', en: 'Manage' },
  'notebooks.close': { zh: '关闭', en: 'Close' },
  'notebooks.changeSlug': { zh: '修改网址标识', en: 'Change URL slug' },
  'notebooks.sharing': { zh: '分享', en: 'Share' },
  'notebooks.accessCode': { zh: '访问码', en: 'Access code' },
  'notebooks.panelSlug': { zh: '修改网址标识', en: 'Change URL slug' },
  'notebooks.panelShare': { zh: '分享笔记本', en: 'Share notebook' },
  'notebooks.panelCode': { zh: '访问码', en: 'Access code' },
  'notebooks.slugWarning': {
    zh: '修改后，旧的网址将无法再访问这个笔记本。',
    en: 'The old URL will stop working once you change this.',
  },
  'notebooks.shareUser': { zh: '用户名或邮箱', en: 'Username or email' },
  'notebooks.shareRole': { zh: '权限', en: 'Role' },
  'notebooks.shareAdd': { zh: '添加', en: 'Add' },
  'notebooks.sharePending': { zh: '待对方接受', en: 'Awaiting acceptance' },
  'notebooks.shareRevoke': { zh: '移除', en: 'Remove' },
  'notebooks.shareEmpty': { zh: '还没有分享给任何人。', en: 'Not shared with anyone yet.' },
  'notebooks.codeEnabled': { zh: '访问码已启用', en: 'Access code is enabled' },
  'notebooks.codeDisabled': { zh: '访问码未启用', en: 'Access code is off' },
  'notebooks.codeHint': {
    zh: '知道访问码的人可以通过链接阅读这个笔记本。',
    en: 'Anyone with the code can read this notebook through its link.',
  },
  'notebooks.codeCurrent': { zh: '当前访问码', en: 'Current access code' },
  'notebooks.copy': { zh: '复制', en: 'Copy' },
  'notebooks.copied': { zh: '已复制', en: 'Copied' },
  'notebooks.codeEnable': { zh: '启用并生成访问码', en: 'Enable and generate code' },
  'notebooks.codeRegenerate': { zh: '重新生成', en: 'Regenerate' },
  'notebooks.codeDisable': { zh: '停用', en: 'Disable' },
  'problem.shareOwner': { zh: '所有者本来就有访问权限。', en: 'The owner already has access.' },
  'notebooks.tabMine': { zh: '我的笔记本', en: 'My notebooks' },
  'notebooks.tabTrash': { zh: '回收站', en: 'Trashed' },
  'notebooks.tabs': { zh: '笔记本分类', en: 'Notebook categories' },
  'notebooks.new': { zh: '新建笔记本', en: 'New notebook' },
  'notebooks.loading': { zh: '加载中…', en: 'Loading…' },
  'notebooks.retry': { zh: '重试', en: 'Retry' },
  'notebooks.emptyPublic': { zh: '还没有公开的笔记本。', en: 'No public notebooks yet.' },
  'notebooks.emptyMine': {
    zh: '你还没有笔记本，新建一个吧。',
    en: 'You have no notebooks yet. Create one.',
  },
  'notebooks.emptyTrash': { zh: '回收站是空的。', en: 'The trash is empty.' },
  'notebooks.emptySearch': { zh: '没有匹配的笔记本。', en: 'No notebooks match your search.' },
  'notebooks.by': { zh: '作者 {name}', en: 'by {name}' },
  'notebooks.updated': { zh: '更新于 {date}', en: 'Updated {date}' },
  'notebooks.private': { zh: '私有', en: 'Private' },
  'notebooks.public': { zh: '公开', en: 'Public' },
  'notebooks.edit': { zh: '编辑', en: 'Edit' },
  'notebooks.makePublic': { zh: '设为公开', en: 'Make public' },
  'notebooks.makePrivate': { zh: '设为私有', en: 'Make private' },
  'notebooks.trash': { zh: '移到回收站', en: 'Move to trash' },
  'notebooks.restore': { zh: '恢复', en: 'Restore' },
  'notebooks.delete': { zh: '永久删除', en: 'Delete forever' },
  'notebooks.confirmTrash': {
    zh: '移到回收站会撤销所有分享和访问码。恢复笔记本不会恢复这些权限。',
    en: 'Moving this notebook to trash revokes all shares and access codes. Restoring it will not restore access.',
  },
  'notebooks.confirmDelete': { zh: '确认永久删除？', en: 'Delete forever?' },
  'notebooks.confirm': { zh: '确认', en: 'Confirm' },
  'notebooks.cancel': { zh: '取消', en: 'Cancel' },
  'notebooks.prev': { zh: '上一页', en: 'Previous' },
  'notebooks.next': { zh: '下一页', en: 'Next' },
  'notebooks.pageOf': { zh: '第 {page} / {total} 页', en: 'Page {page} of {total}' },
  'notebooks.signInHint': {
    zh: '登录后可以创建和管理你的笔记本。',
    en: 'Sign in to create and manage your notebooks.',
  },
  'notebooks.formCreate': { zh: '新建笔记本', en: 'New notebook' },
  'notebooks.formEdit': { zh: '编辑笔记本', en: 'Edit notebook' },
  'notebooks.fieldTitle': { zh: '标题', en: 'Title' },
  'notebooks.fieldDescription': { zh: '描述（可选）', en: 'Description (optional)' },
  'notebooks.fieldSlug': { zh: '网址标识', en: 'URL slug' },
  'notebooks.fieldVisibility': { zh: '可见性', en: 'Visibility' },
  'notebooks.titleRequired': { zh: '请输入标题', en: 'Enter a title' },
  'notebooks.titleTooLong': {
    zh: '标题最多 {max} 个字符',
    en: 'Title must be at most {max} characters',
  },
  'notebooks.descriptionTooLong': {
    zh: '描述最多 {max} 个字符',
    en: 'Description must be at most {max} characters',
  },
  'notebooks.slugInvalid': {
    zh: '只能包含小写字母、数字和单个短横线（最多 {max} 个字符）',
    en: 'Lowercase letters, digits and single dashes only (max {max} characters)',
  },
  'notebooks.save': { zh: '保存', en: 'Save' },
  'notebooks.saving': { zh: '保存中…', en: 'Saving…' },
  'notebooks.create': { zh: '创建', en: 'Create' },
  'notebooks.creating': { zh: '创建中…', en: 'Creating…' },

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
  'register.userNameTooShort': {
    zh: '用户名至少 {min} 个字符',
    en: 'Username must be at least {min} characters',
  },
  'register.userNameTooLong': {
    zh: '用户名最多 {max} 个字符',
    en: 'Username must be at most {max} characters',
  },
  'register.userNameInvalid': {
    zh: '用户名只能包含字母、数字和下划线',
    en: 'Username may only contain letters, digits and underscores',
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
  'register.passwordTooLong': {
    zh: '密码最多 {max} 个字符',
    en: 'Password must be at most {max} characters',
  },
  'problem.publicAccessCodeNotAllowed': {
    zh: '公开笔记本不能设置访问码。',
    en: 'Public notebooks cannot have an access code.',
  },
  'errorBoundary.title': {
    zh: '页面出现了意外错误。',
    en: 'Something went wrong while rendering this page.',
  },
  'errorBoundary.reload': { zh: '重新加载', en: 'Reload' },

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
  'problem.slugTaken': {
    zh: '这个网址标识已被你的另一个笔记本使用。',
    en: 'That URL slug is already used by another notebook.',
  },
  'problem.notebookInTrash': {
    zh: '笔记本在回收站中，请先恢复。',
    en: 'That notebook is in the trash. Restore it first.',
  },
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
export type TranslateFn = (key: MessageKey, params?: Record<string, string | number>) => string;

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
    // Storage can be blocked (private mode, denied cookies, full quota); the store already
    // holds the choice for this session, so the language keeps working without it.
  }
}

function applyDocumentLanguage(locale: Locale): void {
  document.documentElement.lang = locale;
}

export function formatMessage(
  locale: Locale,
  key: MessageKey,
  params?: Record<string, string | number>,
): string {
  const text: string = MESSAGES[key][locale];

  if (!params) {
    return text;
  }

  return Object.entries(params).reduce(
    (result, [name, value]) => result.replaceAll(`{${name}}`, String(value)),
    text,
  );
}

export interface I18nState {
  locale: Locale;
  use: (locale: Locale) => void;
  toggle: () => void;
  t: TranslateFn;
}

export const useI18nStore = create<I18nState>((set, get) => {
  const initial = storedLocale();
  applyDocumentLanguage(initial);

  return {
    locale: initial,
    use: (locale: Locale) => {
      set({ locale });
      // Applied before the write so a blocked storage cannot leave the DOM behind the store.
      applyDocumentLanguage(locale);
      rememberLocale(locale);
    },
    toggle: () => {
      get().use(get().locale === 'zh' ? 'en' : 'zh');
    },
    t: (key: MessageKey, params?: Record<string, string | number>) =>
      formatMessage(get().locale, key, params),
  };
});

export function translate(key: MessageKey, params?: Record<string, string | number>): string {
  return formatMessage(useI18nStore.getState().locale, key, params);
}

export function useTranslator(): TranslateFn {
  const locale = useI18nStore((state) => state.locale);
  return useCallback((key, params) => formatMessage(locale, key, params), [locale]);
}

export function resetI18nStoreForTest(): void {
  const initial = storedLocale();
  applyDocumentLanguage(initial);
  useI18nStore.setState({ locale: initial });
}
