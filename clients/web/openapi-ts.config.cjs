/** @type {import('@hey-api/openapi-ts').UserConfig} */
module.exports = {
  input: 'http://localhost:5080/openapi/v1.json',
  output: { path: 'src/app/core/api' },
  plugins: ['@hey-api/typescript'],
};
