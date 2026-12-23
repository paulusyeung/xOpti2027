import { expect, test } from '@playwright/test'
import { signIn } from './helpers'

test('enter, save, and resume a sale order', async ({ page }) => {
  test.setTimeout(180_000)
  await page.goto('/sign-in')
  await signIn(page, 'manager')
  await expect(page.getByTestId('nav-menu')).toBeVisible()
  await page.goto('/admin/pos')
  await expect(page.getByTestId('pos-order-page')).toBeVisible()

  await page.getByTestId('order-add').click()
  await page.getByTestId('lookup-customer').click()
  await page.getByTestId('customer-lookup-name').locator('input').fill('Demo')
  await page.getByTestId('customer-lookup-find-name').click()
  await page.getByTestId(/^customer-lookup-row-/).first().click()
  await page.getByTestId('customer-lookup-copy').click()
  await expect(page.getByTestId('customer-name').locator('input')).toHaveValue(/Demo/)

  await page.getByTestId('order-add-line').click()
  await page.getByTestId('order-line-0-sku').locator('input').fill('30110359')
  await page.getByTestId('order-line-0-sku').locator('input').blur()
  await expect(page.getByTestId('pos-line-0-amount')).not.toHaveText('0.00')

  await page.getByTestId('pos-line-0-qty').locator('input').fill('2')
  await page.getByTestId('pos-line-0-discount').locator('input').fill('5')
  await expect(page.getByTestId('pos-line-0-amount')).not.toHaveText('0.00')
  const firstAmount = await page.getByTestId('pos-line-0-amount').innerText()

  await page.getByTestId('particular').locator('textarea').fill('e2e order entry')
  await page.getByTestId('pos-save').click()

  const notice = page.getByTestId('pos-notice')
  await expect(notice).toContainText('SA')
  const orderNumber = (await notice.innerText()).match(/SA\d{8}/)![0]

  await page.getByTestId('order-lookup').click()
  await page.getByTestId('order-lookup-number').locator('input').fill(orderNumber.replace(/^SA/, ''))
  await page.getByTestId('order-lookup-ok').click()
  await expect(page.getByTestId('order-line-0-sku').locator('input')).toHaveValue('30110359')
  await expect(page.getByTestId('pos-line-0-qty').locator('input')).toHaveValue('2')
  await expect(page.getByTestId('pos-line-0-discount').locator('input')).toHaveValue('5')
  await expect(page.getByTestId('pos-line-0-amount')).toHaveText(firstAmount)
})
