const app = 'arm.ai-hub.aarbabaev.dev'
const login = 'auth.' + app

export default {
  async fetch(request, env) {
    const url = new URL(request.url)
    const hostname = url.hostname
    if (![app, login].includes(hostname) || url.protocol !== 'https:' || !env.EDGE_KEY)
      return new Response('Unavailable', {status:403})
    if (url.pathname.startsWith('/api/admin') || url.pathname === '/login')
      return new Response('Not found', {status:404})
    const headers = new Headers()
    for (const key of ['accept','content-type','origin','cookie','if-none-match']) {
      if (request.headers.has(key)) headers.set(key, request.headers.get(key))
    }
    headers.set('X-Arm-Key', env.EDGE_KEY)
    headers.set('X-Arm-Host', hostname)
    headers.set('X-Arm-Client', request.headers.get('CF-Connecting-IP') || '')
    // Only forward trusted network metadata for the request that creates the session.
    if (hostname === app && url.pathname.toLowerCase().replace(/\/$/, '') === '/exchange' && request.method === 'POST') {
      const { country, city, asOrganization, asn } = request.cf || {}
      if (country && /^[A-Z]{2}$/.test(country) && country !== 'XX') {
        for (const locale of ['en', 'ru']) {
          const name = new Intl.DisplayNames([locale], { type: 'region' }).of(country)
          headers.set('X-Arm-Country-' + locale, encodeURIComponent(name))
        }
      }
      if (city) headers.set('X-Arm-City', encodeURIComponent(city))
      if (asOrganization || asn) headers.set('X-Arm-Network', encodeURIComponent(asOrganization || 'AS' + asn))
      headers.set('User-Agent', request.headers.get('User-Agent') || '')
    }
    url.hostname = 'arm-hub-origin.aarbabaev.dev'
    const result = await fetch(url, {
      method: request.method, headers, body: request.body, redirect:'manual', cache:'no-store'
    })
    const response = new Response(result.body,result)
    response.headers.set('Referrer-Policy','no-referrer')
    response.headers.set('X-Content-Type-Options','nosniff')
    return response
  }
}
