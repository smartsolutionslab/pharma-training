import js from '@eslint/js';
import vueI18n from '@intlify/eslint-plugin-vue-i18n';
import { defineConfigWithVueTs, vueTsConfigs } from '@vue/eslint-config-typescript';
import pluginVue from 'eslint-plugin-vue';
import globals from 'globals';

/**
 * Where @intlify/vue-i18n/no-raw-text looks besides a template's text: the attributes a reader hears or sees, on any
 * element. Text of punctuation, digits and spaces alone is no language.
 */
const rawTextOptions = {
  attributes: {
    '/.+/': [
      'title',
      'aria-label',
      'aria-description',
      'aria-placeholder',
      'aria-roledescription',
      'aria-valuetext',
      'placeholder',
      'alt',
      'label',
      'description',
      'heading',
      // vue-sonner's Toaster names its region with it (App.vue).
      'container-aria-label',
    ],
  },
  ignorePattern: '^[-–—·…/:()#&|+%\\d\\s]+$',
};

/** Each chosen library bans its alternatives, in every file. */
const libraryBans = [
  {
    group: ['unplugin-vue-router', 'unplugin-vue-router/*'],
    message: 'Routes are declared in src/router.ts and src/modules/*/routes.ts (docs/adr).',
  },
  {
    group: ['vuex', 'mobx', 'mobx-*', 'swrv', '@apollo/*', '@vue/apollo-*', '@pinia/colada'],
    message: 'Server data: the generated TanStack Query hooks; client state: Pinia stores (docs/adr).',
  },
  {
    group: [
      'primevue',
      'vuetify',
      'quasar',
      'element-plus',
      'ant-design-vue',
      'naive-ui',
      '@headlessui/vue',
      'radix-vue',
    ],
    message: 'Use the shadcn-vue components in src/components/ui (docs/adr).',
  },
  {
    group: ['@copilotkit/*'],
    message: 'Talk to the agents through the AgentPanel in src/agents, on @ag-ui/client (docs/adr).',
  },
  {
    group: ['@formkit/*', '@tanstack/vue-form', '@vee-validate/zod'],
    message: 'Use vee-validate with toTypedSchema from src/forms/toTypedSchema (docs/adr).',
  },
  { group: ['yup', 'joi', 'valibot'], message: 'Use zod (docs/adr).' },
  { group: ['ag-grid-*'], message: 'Use DataTable from src/components/ui (docs/adr).' },
  {
    group: ['chart.js', 'vue-chartjs'],
    message: 'Use DataChart from src/components/DataChart.vue (docs/adr).',
  },
];

/** vue-sonner's toast gives a toast no role: every toast goes through notify (src/lib/notify.ts). */
const toastBan = {
  name: 'vue-sonner',
  importNames: ['toast'],
  message: 'Report with notify.success or notify.failure from @/lib/notify, which gives the toast its role.',
};

/** The selectors that keep a toast's text and a formatted value in the catalogs (docs/adr/0007). */
const i18nSyntax = [
  {
    selector: "CallExpression[callee.object.name='notify'] > :matches(Literal, TemplateLiteral)",
    message: 'notify takes t(...)',
  },
  {
    selector:
      "CallExpression[callee.property.name=/^toLocale(Date|Time)?String$/], NewExpression[callee.object.name='Intl'], " +
      "CallExpression[callee.object.name='Intl']",
    message: 'format with d()/n() (src/i18n/formats.ts)',
  },
];

/** AG-UI's HttpAgent is made in src/agents/connectAgent.ts alone, the one call to the host written by hand (docs/adr/0059). */
const agentTransport = [
  {
    // An import named with a string literal (import { 'HttpAgent' as Agent }) has a value, not a name.
    selector: "ImportSpecifier:matches([imported.name='HttpAgent'], [imported.value='HttpAgent'])",
    message: 'Talk to an agent through connectAgent; only src/agents/connectAgent.ts calls the host by hand.',
  },
  {
    // A re-export lets another module import HttpAgent under a name lint does not know.
    selector:
      "ExportNamedDeclaration[source] > ExportSpecifier:matches([local.name='HttpAgent'], [local.value='HttpAgent'])",
    message: 'Talk to an agent through connectAgent; only src/agents/connectAgent.ts calls the host by hand.',
  },
];

export default defineConfigWithVueTs(
  {
    ignores: [
      // Build output, then the files a generator writes.
      'dist',
      'src/api/generated.ts',
    ],
  },
  js.configs.recommended,
  pluginVue.configs['flat/essential'],
  vueTsConfigs.strict,
  {
    files: ['**/*.{ts,vue}'],
    languageOptions: { globals: globals.browser },
    rules: {
      'no-restricted-imports': [
        'error',
        {
          patterns: libraryBans,
        },
      ],
    },
  },
  {
    // A test waits for a condition, not a count: a fixed number of yields passes on a fast machine and fails on a
    // loaded CI runner. Necessary, not sufficient; docs/adr says what these selectors cannot see.
    files: ['**/*.test.ts'],
    rules: {
      'no-restricted-syntax': [
        'error',
        {
          selector:
            "ForStatement[test] AwaitExpression > NewExpression[callee.name='Promise'], " +
            "ForOfStatement AwaitExpression > NewExpression[callee.name='Promise'], " +
            "ForInStatement AwaitExpression > NewExpression[callee.name='Promise']",
          message:
            'A fixed count of timer yields is not a bound on work that advances in another phase of the event loop. ' +
            'Wait for the condition: findBy* or waitFor. To drive fake timers, use vi.advanceTimersByTimeAsync.',
        },
        {
          selector:
            ':matches(' +
            "ExpressionStatement[expression.type='AwaitExpression'][expression.argument.callee.name='Promise'], " +
            "ExpressionStatement[expression.type='AwaitExpression'][expression.argument.callee.name=/^(settle|sleep|delay|wait|pause|tick|nextTick|flushPromises|setTimeout)$/], " +
            "ExpressionStatement[expression.type='AwaitExpression'][expression.argument.callee.name='act'][expression.argument.arguments.0.body.body.length=0]" +
            ") + ExpressionStatement:has(CallExpression[callee.name='expect'])",
          message:
            'A settle may not immediately precede an assertion: it assumes the work finished in time. ' +
            'Wait for the condition: findBy* or waitFor.',
        },
      ],
    },
  },
  {
    // AG-UI's run is a server-sent event stream the generated client cannot make, so connectAgent is the one call to
    // the host written by hand (docs/adr). Everywhere else a call goes through src/api, which sets the token. Lint bans
    // the names a call is made with, not the shapes of calls.
    files: ['src/**/*.{ts,vue}'],
    // uploadToStorage PUTs a chapter's file to the signed storage URL the host issued, not to the host (ADR 0002).
    ignores: [
      'src/api/baseApi.ts',
      'src/agents/connectAgent.ts',
      'src/modules/editorial/uploadToStorage.ts',
      '**/*.test.*',
    ],
    rules: {
      'no-restricted-globals': [
        'error',
        ...['fetch', 'XMLHttpRequest', 'Headers', 'EventSource'].map((name) => ({
          name,
          message: 'Call the host through src/api; only src/agents/connectAgent.ts calls the host by hand.',
        })),
      ],
      'no-restricted-properties': [
        'error',
        ...['window', 'globalThis', 'self'].flatMap((object) =>
          ['fetch', 'XMLHttpRequest', 'Headers', 'HttpAgent', 'EventSource'].map((property) => ({
            object,
            property,
            message: 'Call the host through src/api; only src/agents/connectAgent.ts calls the host by hand.',
          })),
        ),
        {
          property: 'HttpAgent',
          message: 'Talk to an agent through connectAgent; only src/agents/connectAgent.ts calls the host by hand.',
        },
      ],
      // The HttpAgent import ban is in no-restricted-syntax's last block below: a later block that sets a rule replaces
      // the earlier one whole, so the ban lives with the i18n selectors.
    },
  },
  {
    // eslint's own rules do not read a template, whose expressions reach what <script setup> exposes.
    files: ['src/**/*.vue'],
    rules: {
      'vue/no-restricted-syntax': [
        'error',
        {
          selector:
            'Identifier[name=/^(fetch|XMLHttpRequest|Headers|HttpAgent|EventSource)$/]' +
            ':not(MemberExpression[computed=false] > .property, Property[shorthand=false] > .key), ' +
            'MemberExpression[object.name=/^(window|globalThis|self)$/]' +
            ':matches([property.name=/^(fetch|XMLHttpRequest|Headers|HttpAgent|EventSource)$/], ' +
            '[property.value=/^(fetch|XMLHttpRequest|Headers|HttpAgent|EventSource)$/]), ' +
            "MemberExpression[property.name='HttpAgent'], MemberExpression[property.value='HttpAgent']",
          message: 'Call the host through src/api; only src/agents/connectAgent.ts calls the host by hand.',
        },
      ],
    },
  },
  {
    // The query client sees a mutation's own onError only on its hook: TanStack Query keeps one given to mutate or
    // mutateAsync out of the mutation's options, so the client would report that failure a second time (docs/adr).
    files: ['src/**/*.{ts,vue}'],
    plugins: {
      'query-errors': {
        rules: {
          'on-error-on-the-hook': {
            meta: { type: 'problem' },
            create(context) {
              const methods = new Set(['mutate', 'mutateAsync']);
              // What a mutation is: the result of TanStack Query's useMutation or of a generated hook.
              const mutationHooks = (source, imported) =>
                ((source === '@tanstack/react-query' || source === '@tanstack/vue-query') &&
                  imported === 'useMutation') ||
                (/(^|\/)api\/generated$/.test(source) && /^use[A-Z]/.test(imported));
              const mutations = new Set();
              const mutates = new Set();
              const calls = [];
              const variableOf = (identifier) => {
                for (let scope = context.sourceCode.getScope(identifier); scope; scope = scope.upper) {
                  const variable = scope.set.get(identifier.name);
                  if (variable) {
                    return variable;
                  }
                }
                return undefined;
              };
              // In a component's template a name is a v-for or slot variable of an element around it, or else the
              // script's.
              const templateVariableOf = (identifier) => {
                for (let node = identifier.parent; node; node = node.parent) {
                  if (
                    node.type === 'VElement' &&
                    node.variables.some((variable) => variable.id.name === identifier.name)
                  ) {
                    return undefined;
                  }
                }
                const { globalScope } = context.sourceCode.scopeManager;
                for (const scope of [...globalScope.childScopes, globalScope]) {
                  const variable = scope.set.get(identifier.name);
                  if (variable) {
                    return variable;
                  }
                }
                return undefined;
              };
              // An optional call or member (a?.b, a?.()) is the same call inside a ChainExpression.
              const unchained = (node) => (node?.type === 'ChainExpression' ? node.expression : node);
              // A member's name, written a.name, a['name'] or a[`name`]; undefined when lint cannot read it.
              const memberName = (member) => {
                const { computed, property } = member;
                if (!computed) {
                  return property.type === 'Identifier' ? property.name : undefined;
                }
                if (property.type === 'Literal' && typeof property.value === 'string') {
                  return property.value;
                }
                return property.type === 'TemplateLiteral' && property.expressions.length === 0
                  ? property.quasis[0].value.cooked
                  : undefined;
              };
              // A hook imported by name (renamed or not) or reached through a namespace import. One re-exported by a
              // module of the project's own is not followed.
              const createsAMutation = (node) => {
                const call = unchained(node);
                if (call?.type !== 'CallExpression') {
                  return false;
                }
                const { callee } = call;
                const named = callee.type === 'Identifier';
                const through = named ? callee : callee.type === 'MemberExpression' ? callee.object : undefined;
                const definition = through?.type === 'Identifier' ? variableOf(through)?.defs[0] : undefined;
                if (definition?.type !== 'ImportBinding') {
                  return false;
                }
                const source = definition.parent.source.value;
                if (named) {
                  return (
                    definition.node.type === 'ImportSpecifier' &&
                    mutationHooks(source, definition.node.imported.name ?? definition.node.imported.value)
                  );
                }
                return definition.node.type === 'ImportNamespaceSpecifier' && mutationHooks(source, memberName(callee));
              };
              const keyName = (property) =>
                property.computed
                  ? undefined
                  : property.key.type === 'Identifier'
                    ? property.key.name
                    : property.key.value;
              // Whether options may hold an onError: 'onError', 'unknown' when lint cannot read them, or undefined.
              const onErrorIn = (options, seen, resolve) => {
                if (options.type === 'ObjectExpression') {
                  for (const property of options.properties) {
                    const found =
                      property.type === 'SpreadElement'
                        ? onErrorIn(property.argument, seen, resolve)
                        : property.computed
                          ? 'unknown'
                          : keyName(property) === 'onError'
                            ? 'onError'
                            : undefined;
                    if (found) {
                      return found;
                    }
                  }
                  return undefined;
                }
                if (options.type === 'Identifier') {
                  const variable = resolve(options);
                  // The built-in undefined (a global no declaration makes), unless something shadows it: no options.
                  if (options.name === 'undefined' && (!variable || variable.defs.length === 0)) {
                    return undefined;
                  }
                  const definition = variable?.defs.length === 1 ? variable.defs[0] : undefined;
                  const constant =
                    definition?.type === 'Variable' &&
                    definition.parent.kind === 'const' &&
                    definition.node.id.type === 'Identifier' &&
                    definition.node.init;
                  if (!constant || seen.has(variable)) {
                    return 'unknown';
                  }
                  return onErrorIn(definition.node.init, new Set(seen).add(variable), resolve);
                }
                return 'unknown';
              };
              const judge = (call, resolve) => {
                const { callee } = call;
                const isMutate =
                  callee.type === 'Identifier'
                    ? mutates.has(resolve(callee))
                    : callee.type === 'MemberExpression' &&
                      methods.has(memberName(callee)) &&
                      callee.object.type === 'Identifier' &&
                      mutations.has(resolve(callee.object));
                const found = isMutate ? onErrorIn(call.arguments[1], new Set(), resolve) : undefined;
                if (found === 'onError') {
                  context.report({
                    node: call.arguments[1],
                    message:
                      "Give the mutation's onError to its hook ({ onError } in useMutation, { mutation: { onError } } in a " +
                      'generated hook): the query client sees only that one, and reports this failure a second time.',
                  });
                } else if (found === 'unknown') {
                  context.report({
                    node: call.arguments[1],
                    message:
                      "Pass mutate's options as an object, or a const one, lint can read: an onError in them would be " +
                      'reported a second time, since the query client sees only the one on the hook.',
                  });
                }
              };
              const visitor = {
                VariableDeclarator: (declarator) => {
                  if (!createsAMutation(declarator.init)) {
                    return;
                  }
                  if (declarator.id.type === 'Identifier') {
                    context.sourceCode.getDeclaredVariables(declarator).forEach((variable) => mutations.add(variable));
                    return;
                  }
                  for (const property of declarator.id.type === 'ObjectPattern' ? declarator.id.properties : []) {
                    const local = property.value?.type === 'AssignmentPattern' ? property.value.left : property.value;
                    if (
                      property.type === 'Property' &&
                      methods.has(keyName(property)) &&
                      local?.type === 'Identifier'
                    ) {
                      mutates.add(variableOf(local));
                    }
                  }
                },
                CallExpression: (call) => {
                  if (call.arguments.length > 1) {
                    calls.push(call);
                  }
                },
                // Judged once every declaration is known, since a function may call a mutation declared below it.
                'Program:exit': () => calls.forEach((call) => judge(call, variableOf)),
              };
              // A component's template is judged after its script, whose mutations it calls (vue-eslint-parser).
              const templateBody = context.sourceCode.parserServices?.defineTemplateBodyVisitor;
              const templateCalls = {
                CallExpression: (call) => {
                  if (call.arguments.length > 1) {
                    judge(call, templateVariableOf);
                  }
                },
              };
              return templateBody ? templateBody(templateCalls, visitor) : visitor;
            },
          },
        },
      },
    },
    rules: { 'query-errors/on-error-on-the-hook': 'error' },
  },
  {
    // Every animation runs only without prefers-reduced-motion: reduce (docs/adr). An animate-* or transition* class
    // carries motion-safe: (or motion-reduce:), whether it is in a script's string or in a template.
    files: ['src/**/*.{ts,vue}'],
    ignores: ['**/*.test.*'],
    plugins: {
      motion: {
        rules: {
          'respect-reduced-motion': {
            meta: { type: 'problem' },
            create(context) {
              const unguarded =
                /(?<=^|\s)((?!\S*motion-(?:safe|reduce):)(?:\S*:)?(?:animate-(?!none(?:\s|$))\S+|transition(?:-(?!none(?:\s|$))\S+)?))(?=\s|$)/g;
              const check = (node, text) => {
                for (const [, name] of text.matchAll(unguarded)) {
                  context.report({
                    node,
                    message: `'${name}' animates whatever the reader's motion settings: write motion-safe:${name}.`,
                  });
                }
              };
              const script = {
                Literal: (node) => typeof node.value === 'string' && check(node, node.value),
                TemplateElement: (node) => check(node, node.value.raw),
              };
              // A .vue file's template is not the script's tree: its parser visits the template's attributes apart.
              const template = context.sourceCode.parserServices?.defineTemplateBodyVisitor;
              return template ? template({ ...script, VLiteral: (node) => check(node, node.value) }, script) : script;
            },
          },
        },
      },
    },
    rules: { 'motion/respect-reduced-motion': 'error' },
  },
  {
    // Every text a user sees comes from a key in both catalogs (docs/adr/0007): a raw text in a template, or in an
    // attribute a reader hears or sees, fails. Never turn it off: src/i18n/i18nGuard.test.ts fails the tests then.
    // A comment in a component cannot turn it off either: no eslint-disable, with or without a rule list, and no config
    // comment has an effect in one. noInlineConfig covers the script's comments; a template's <!-- eslint-disable -->
    // is eslint-plugin-vue's own, read by vue/comment-directive, which is off here so that it has no effect either.
    files: ['src/**/*.vue'],
    ignores: ['**/*.test.*'],
    linterOptions: { noInlineConfig: true },
    plugins: { '@intlify/vue-i18n': vueI18n },
    settings: { 'vue-i18n': { messageSyntaxVersion: '^11.0.0' } },
    rules: {
      '@intlify/vue-i18n/no-raw-text': ['error', rawTextOptions],
      'vue/comment-directive': 'off',
    },
  },
  {
    // HTML put on the page runs whatever it holds: an editor's Markdown reaches the page only through MarkdownView,
    // which renders it sanitised (src/lib/markdown.ts). src/lib/noVHtml.test.ts keeps this from being turned off.
    files: ['src/**/*.vue'],
    rules: { 'vue/no-v-html': 'error' },
  },
  {
    files: ['src/components/MarkdownView.vue'],
    rules: { 'vue/no-v-html': 'off' },
  },
  {
    // A toast's text and a formatted date or number come from the catalogs and their formats too (docs/adr/0007).
    files: ['src/**/*.{ts,vue}'],
    ignores: ['**/*.test.*'],
    rules: {
      'no-restricted-syntax': ['error', ...i18nSyntax, ...agentTransport],
      // The library bans stay: a rule's options in a later block replace the earlier ones whole.
      'no-restricted-imports': ['error', { patterns: libraryBans, paths: [toastBan] }],
    },
  },
  {
    // connectAgent is the one place that makes an HttpAgent (docs/adr/0059); the i18n selectors still hold there.
    files: ['src/agents/connectAgent.ts'],
    rules: { 'no-restricted-syntax': ['error', ...i18nSyntax] },
  },
  {
    // notify is the one place that calls vue-sonner's toast.
    files: ['src/lib/notify.ts'],
    rules: { 'no-restricted-imports': ['error', { patterns: libraryBans }] },
  },
);
