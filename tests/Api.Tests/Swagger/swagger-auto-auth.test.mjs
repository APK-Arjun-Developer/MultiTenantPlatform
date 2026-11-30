import assert from 'node:assert/strict'
import test from 'node:test'

test('Swagger preserves request behavior and manages auth state', async () => {
    const calls = []
    const storage = new Map()
    const authorized = []
    const nextResponse = { ok: true, clone: () => ({ json: async () => ({
        accessToken: 'test-access',
        refreshToken: 'test-refresh',
    }) }) }

    globalThis.localStorage = {
        getItem: key => storage.get(key),
        setItem: (key, value) => storage.set(key, value),
        removeItem: key => storage.delete(key),
    }
    globalThis.window = {
        fetch: async (...args) => {
            calls.push(args)
            return nextResponse
        },
        ui: { preauthorizeApiKey: (...args) => authorized.push(args) },
    }

    try {
        await import('../../../src/Api/wwwroot/swagger-ui/swagger-auto-auth.js')
        assert.equal(await window.fetch({ url: '/AUTH/LOGIN' }), nextResponse)
        assert.deepEqual(authorized.pop(), ['Bearer', 'test-access'])
        assert.equal(storage.get('swagger_refresh_token'), 'test-refresh')

        await window.fetch('/auth/refresh', { method: 'POST', body: '{}' })
        assert.deepEqual(JSON.parse(calls.at(-1)[1].body), { refreshToken: 'test-refresh' })
        await window.fetch('/auth/refresh', { body: 'plain text' })
        assert.equal(calls.at(-1)[1].body, 'plain text')
        await window.fetch('/auth/refresh')
        assert.equal(calls.at(-1).length, 1)

        await window.fetch('/auth/logout')
        assert.equal(storage.size, 0)
        assert.deepEqual(authorized.pop(), ['Bearer', ''])

        let logoutCalled = false
        window.ui.authActions = { logout: () => { logoutCalled = true } }
        await window.fetch('/auth/logout')
        assert.equal(logoutCalled, true)

        delete window.ui
        await window.fetch('/auth/login')
        await window.fetch('/auth/logout')
        await window.fetch(undefined)
        assert.equal(storage.size, 0)

        nextResponse.ok = false
        await window.fetch('/auth/login')
        assert.equal(storage.size, 0)

        nextResponse.ok = true
        nextResponse.clone = () => ({ json: async () => null })
        await window.fetch('/auth/login')
        assert.equal(storage.size, 0)

        nextResponse.clone = () => ({ json: async () => { throw new SyntaxError('Invalid JSON') } })
        await window.fetch('/auth/login')
        assert.equal(storage.size, 0)
    } finally {
        delete globalThis.window
        delete globalThis.localStorage
    }
})
