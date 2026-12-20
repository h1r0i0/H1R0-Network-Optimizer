const version = "network-shell-10"
const files = ["./","index.html","app.js","style.css","app.webmanifest","192.png","512.png"]
const urls = files.map(file => new URL(file, self.registration.scope).href)
self.addEventListener("install", event => event.waitUntil(caches.open(version).then(cache => cache.addAll(urls))))
self.addEventListener("activate", event => event.waitUntil(caches.keys().then(keys =>
  Promise.all(keys.filter(k => k.startsWith("network-shell-") && k !== version).map(k => caches.delete(k))))))
self.addEventListener("fetch", event => {
  const request = event.request
  if (request.method === "GET" && urls.includes(request.url))
    event.respondWith(caches.open(version).then(async cache => await cache.match(request) || fetch(request)))
})
