// Local stand-in for Magento's token and updateProductPrices calls, for ETISPriceMagentoTest. Listens on localhost only.
const http = require('http');
const TOKEN = 'stub-price-token';
http.createServer((req, res) => {
  let body = '';
  req.on('data', d => body += d).on('end', () => {
    const send = (code, text, type = 'application/json') => { console.log(req.url, code, body.length); res.writeHead(code, { 'Content-Type': type }); res.end(text); };
    if (req.url === '/token') {
      const login = JSON.parse(body);
      return login.username === 'stub-user' && login.password === 'stub-password'
        ? send(200, JSON.stringify(TOKEN)) : send(401, '{"message":"stub: wrong user or password"}');
    }
    if (req.headers.authorization !== 'Bearer ' + TOKEN) return send(401, '{"message":"stub: no token"}');
    if (req.url.startsWith('/rest/all/V1/products?')) {
      const skus = new URL(req.url, 'http://localhost').searchParams.get('searchCriteria[filter_groups][0][filters][0][value]').split(',');
      return send(200, JSON.stringify({ items: skus.filter(s => s !== 'TEST-MAG-MISSING').map(sku => ({ sku, price: sku === 'TEST-MAG-HIGH' ? 500 : 500.5,
        custom_attributes: sku !== 'TEST-MAG-SPECIAL' ? [] : [{ attribute_code: 'special_price', value: '300.000000' }, { attribute_code: 'special_from_date', value: '2020-01-01 00:00:00' }] })) }));
    }
    if (req.url === '/graphql-error') return send(200, '{"errors":[{"message":"stub schema error"}]}');
    if (req.url === '/html') return send(200, '<html>maintenance</html>', 'text/html');
    const input = JSON.parse(body).variables.input;
    const items = input.filter(i => i.sku !== 'TEST-MAG-SILENT').map(i => i.sku === 'TEST-MAG-REFUSED'
      ? { sku: i.sku, success: false, message: 'Product not found.' } : { sku: i.sku, success: true, message: 'Price saved.' });
    console.log(JSON.stringify(input.slice(0, 5)));
    send(200, JSON.stringify({ data: { updateProductPrices: { updated_count: items.filter(i => i.success).length, failed_count: items.filter(i => !i.success).length, items } } }));
  });
}).listen(8765, 'localhost', () => console.log('listening'));
