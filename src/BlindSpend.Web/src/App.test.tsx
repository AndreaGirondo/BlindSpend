import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { App } from './App'
import { json, mockApi } from './test/mockApi'

const user = { email: 'user@example.com' }
const emptyMonth = () => json({ month: '2026-11', totalSpent: 0, lines: [] })
const unauthorized = () => json({ title: 'Unauthorized' }, 401)

describe('App, signed in', () => {
  it('opens on the spending dashboard', async () => {
    mockApi({ 'GET /api/auth/me': () => json(user), 'GET /api/spending': emptyMonth })

    render(<App />)

    expect(await screen.findByRole('heading', { name: 'Spending' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Spending' })).toHaveAttribute('aria-current', 'page')
    expect(screen.getByText(user.email)).toBeInTheDocument()
  })

  it('switches screen from the navigation and keeps it in the URL', async () => {
    mockApi({
      'GET /api/auth/me': () => json(user),
      'GET /api/spending': emptyMonth,
      'GET /api/transparency-log': () => json([]),
    })
    render(<App />)

    await userEvent.click(await screen.findByRole('link', { name: 'Transparency log' }))

    expect(await screen.findByRole('heading', { name: 'Transparency log' })).toBeInTheDocument()
    expect(window.location.hash).toBe('#transparency')
  })

  it('goes back to the sign-in page after signing out', async () => {
    const calls = mockApi({
      'GET /api/auth/me': () => json(user),
      'GET /api/spending': emptyMonth,
      'POST /api/auth/logout': () => new Response(null, { status: 204 }),
    })
    render(<App />)

    await userEvent.click(await screen.findByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(calls.find('POST', '/api/auth/logout')[0].headers.get('X-BlindSpend-Csrf')).toBe('1')
  })

  it('says so when signing out fails', async () => {
    mockApi({
      'GET /api/auth/me': () => json(user),
      'GET /api/spending': emptyMonth,
      'POST /api/auth/logout': () => json({}, 500),
    })
    render(<App />)

    await userEvent.click(await screen.findByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('You are still signed in')
  })

  it('asks to sign in again when the session has expired', async () => {
    mockApi({ 'GET /api/auth/me': () => json(user), 'GET /api/spending': unauthorized })

    render(<App />)

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
  })
})

describe('App, signed out', () => {
  it('shows the sign-in page and requests no data', async () => {
    const calls = mockApi({ 'GET /api/auth/me': unauthorized })

    render(<App />)

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(calls.requests).toHaveLength(1)
  })

  it('opens the dashboard after signing in', async () => {
    const calls = mockApi({
      'GET /api/auth/me': unauthorized,
      'POST /api/auth/login': () => json(user),
      'GET /api/spending': emptyMonth,
    })
    render(<App />)

    await userEvent.type(await screen.findByLabelText('Email'), user.email)
    await userEvent.type(screen.getByLabelText('Password'), 'a long test passphrase')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('heading', { name: 'Spending' })).toBeInTheDocument()
    expect(calls.find('POST', '/api/auth/login')[0].headers.get('X-BlindSpend-Csrf')).toBe('1')
  })

  it('offers to retry when the server cannot be reached', async () => {
    let up = false
    mockApi({
      'GET /api/auth/me': () => (up ? json(user) : json({}, 500)),
      'GET /api/spending': emptyMonth,
    })
    render(<App />)

    const retry = await screen.findByRole('button', { name: 'Try again' })
    up = true
    await userEvent.click(retry)

    expect(await screen.findByRole('heading', { name: 'Spending' })).toBeInTheDocument()
  })
})
