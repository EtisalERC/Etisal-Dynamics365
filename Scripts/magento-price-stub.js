// Local stand-in for Magento's token, updateProductPrices and product calls, for ETISPriceMagentoTest and ETISMagentoProductTest. Listens on localhost only.
const http = require('http');
const TOKEN = 'stub-price-token';
let products, posts, missingSku;
const reset = sku => { products = { 'TEST-NEW-EXISTS': 11 }; posts = {}; missingSku = sku; };
reset('');
const missing = sku => sku === 'TEST-MAG-REFUSED' || (sku === missingSku && !products[sku]);
http.createServer((req, res) => {
  let body = '';
  req.on('data', d => body += d).on('end', () => {
    const send = (code, text, type = 'application/json') => { console.log(req.url, code, body.length); res.writeHead(code, { 'Content-Type': type }); res.end(text); };
    if (req.url === '/token') {
      const login = JSON.parse(body);
      return login.username === 'stub-user' && login.password === 'stub-password'
        ? send(200, JSON.stringify(TOKEN)) : send(401, '{"message":"stub: wrong user or password"}');
    }
    // Forgets the created products; the price of the given SKU is refused until the product is created.
    if (req.url.startsWith('/reset?missing=')) {
      reset(decodeURIComponent(req.url.slice(15)));
      return send(200, 'ok', 'text/plain');
    }
    if (req.url.startsWith('/posts?sku=')) {
      const p = posts[decodeURIComponent(req.url.slice(11))] || { count: 0, body: '' };
      return send(200, p.count + '|' + p.body, 'text/plain');
    }
    if (req.headers.authorization !== 'Bearer ' + TOKEN) return send(401, '{"message":"stub: no token"}');
    if (req.url === '/graphql-error') return send(200, '{"errors":[{"message":"stub schema error"}]}');
    if (req.url === '/html') return send(200, '<html>maintenance</html>', 'text/html');
    if (req.url.startsWith('/rest/')) {
      const base = '/rest/V1/products';
      if (req.url !== base && !req.url.startsWith(base + '/')) return send(404, '{"message":"Request does not match any route."}');
      if (req.method === 'GET') {
        const sku = decodeURIComponent(req.url.slice(base.length + 1));
        if (sku === 'TEST-NEW-UNCLEAR') return send(404, '<html>maintenance</html>', 'text/html');
        if (sku === 'TEST-NEW-NOID') return send(200, '{}');
        return products[sku] ? send(200, JSON.stringify({ id: products[sku], sku }))
          : send(404, JSON.stringify({ message: 'The product with SKU "%1" does not exist.', parameters: [sku] }));
      }
      const product = JSON.parse(body).product;
      posts[product.sku] = { count: ((posts[product.sku] || {}).count || 0) + 1, body };
      if (product.sku === 'TEST-NEW-BAD') return send(400, '{"message":"stub: bad product"}');
      products[product.sku] = 1000 + Object.keys(products).length;
      return send(200, JSON.stringify({ id: products[product.sku], ...product }));
    }
    const input = JSON.parse(body).variables.input;
    const items = input.filter(i => i.sku !== 'TEST-MAG-SILENT').map(i => missing(i.sku)
      ? { sku: i.sku, success: false, message: 'Product not found.' } : { sku: i.sku, success: true, message: 'Price saved.' });
    console.log(JSON.stringify(input.slice(0, 5)));
    send(200, JSON.stringify({ data: { updateProductPrices: { updated_count: items.filter(i => i.success).length, failed_count: items.filter(i => !i.success).length, items } } }));
  });
}).listen(8765, 'localhost', () => console.log('listening'));
