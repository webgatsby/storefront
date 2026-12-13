// Write path: fill a basket and check out. Measures the synchronous part (until 202 Accepted);
// the saga continues asynchronously.
// Run: k6 run load/checkout.js -e BASE_URL=http://localhost:5100 -e KEYCLOAK_URL=https://localhost:8080 --insecure-skip-tls-verify
import http from 'k6/http';
import { check } from 'k6';
import { uuidv4 } from 'https://jslib.k6.io/k6-utils/1.4.0/index.js';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5100';
const KEYCLOAK_URL = __ENV.KEYCLOAK_URL || 'https://localhost:8080';

export const options = {
  vus: 10,
  duration: '1m',
  thresholds: {
    http_req_failed: ['rate<0.01'],
    'http_req_duration{name:checkout}': ['p(95)<300'],
  },
};

export function setup() {
  const token = http.post(`${KEYCLOAK_URL}/realms/storefront/protocol/openid-connect/token`, {
    grant_type: 'password',
    client_id: 'storefront-public',
    username: 'alice',
    password: 'alice',
  }).json('access_token');
  const products = http.get(`${BASE_URL}/api/catalog/products?search=desk`).json('items');
  return { token, productId: products[0].id };
}

export default function ({ token, productId }) {
  const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };

  const put = http.put(`${BASE_URL}/api/basket/items/${productId}`, JSON.stringify({ quantity: 1 }), { headers, tags: { name: 'basket' } });
  check(put, { 'basket 204': (r) => r.status === 204 });

  const checkout = http.post(
    `${BASE_URL}/api/basket/checkout`,
    JSON.stringify({ recipient: 'Load Test', street: '1 Bench St', city: 'Perf', postalCode: '00000', country: 'US' }),
    { headers: { ...headers, 'Idempotency-Key': uuidv4() }, tags: { name: 'checkout' } },
  );
  check(checkout, { 'checkout 202': (r) => r.status === 202 });
}
