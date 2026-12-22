import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { json, mockApi } from '../test/mockApi'
import { SignIn } from './SignIn'

const password = 'a long test passphrase'

async function fillAndSubmit(button: string) {
  await userEvent.type(screen.getByLabelText('Email'), 'user@example.com')
  await userEvent.type(screen.getByLabelText('Password'), password)
  await userEvent.click(screen.getByRole('button', { name: button }))
}

describe('SignIn', () => {
  it('explains a refused sign-in', async () => {
    mockApi({ 'POST /api/auth/login': () => json({ title: 'Unauthorized' }, 401) })
    const onSignedIn = vi.fn()
    render(<SignIn onSignedIn={onSignedIn} />)

    await fillAndSubmit('Sign in')

    expect(await screen.findByRole('alert')).toHaveTextContent('Wrong email or password')
    expect(onSignedIn).not.toHaveBeenCalled()
  })

  it('creates an account', async () => {
    const calls = mockApi({ 'POST /api/auth/register': () => json({ email: 'user@example.com' }) })
    const onSignedIn = vi.fn()
    render(<SignIn onSignedIn={onSignedIn} />)

    await userEvent.click(screen.getByRole('button', { name: 'Create an account' }))
    await fillAndSubmit('Create account')

    expect(onSignedIn).toHaveBeenCalledWith({ email: 'user@example.com' })
    expect(await calls.find('POST', '/api/auth/register')[0].json()).toEqual({ email: 'user@example.com', password })
  })

  it('shows what the API refused when creating an account', async () => {
    mockApi({
      'POST /api/auth/register': () => json({ errors: { Email: ['This email already has an account.'] } }, 400),
    })
    render(<SignIn onSignedIn={vi.fn()} />)

    await userEvent.click(screen.getByRole('button', { name: 'Create an account' }))
    await fillAndSubmit('Create account')

    expect(await screen.findByRole('alert')).toHaveTextContent('This email already has an account.')
  })
})
