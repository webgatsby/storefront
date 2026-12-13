// Catalog read path through the gateway: listing, search and product details.
// Run: k6 run load/catalog-browse.js -e BASE_URL=http://localhost:5100
import http from 'k6/http';
import { check } from 'k6';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5100';
const SEARCH_TERMS = ['keyboard', 'monitor', 'mouse', 'usb', 'desk'];

export const options = {
  scenarios: {
    browse: {
      executor: 'constant-arrival-rate',
      rate: 200,
      timeUnit: '1s',
      duration: '1m',
      preAllocatedVUs: 50,
      maxVUs: 200,
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    'http_req_duration{name:list}': ['p(95)<100'],
    'http_req_duration{name:details}': ['p(95)<50'],
  },
};

export function setup() {
  const page = http.get(`${BASE_URL}/api/catalog/products?limit=100`).json();
  return { ids: page.items.map((p) => p.id) };
}

export default function ({ ids }) {
  const term = SEARCH_TERMS[Math.floor(Math.random() * SEARCH_TERMS.length)];
  const list = http.get(`${BASE_URL}/api/catalog/products?search=${term}&limit=20`, { tags: { name: 'list' } });
  check(list, { 'list 200': (r) => r.status === 200 });

  const id = ids[Math.floor(Math.random() * ids.length)];
  const details = http.get(`${BASE_URL}/api/catalog/products/${id}`, { tags: { name: 'details' } });
  check(details, { 'details 200': (r) => r.status === 200 });
}
