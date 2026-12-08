import { ClaimForm, toRequest, validateClaimForm } from './submit-claim';

function form(overrides: Partial<ClaimForm> = {}): ClaimForm {
  return {
    marketCode: 'MKT-A', line: 'Motor', incidentType: 'Collision', incidentDate: '2026-12-01', description: ' Rear-ended ',
    location: 'Main Street', amountClaimed: 1250.5, policyNumber: 'POL-1', vehicleRegistration: 'AB12 CDE',
    propertyAddress: '1 Old Address', ...overrides,
  };
}

describe('validateClaimForm', () => {
  it('accepts a complete motor claim', () => {
    expect(validateClaimForm(form(), ['Collision', 'Theft'])).toEqual([]);
  });

  it('asks for the field that belongs to the chosen line', () => {
    expect(validateClaimForm(form({ vehicleRegistration: ' ' }), ['Collision'])).toEqual(['Enter the vehicle registration.']);
    expect(validateClaimForm(form({ line: 'Property', incidentType: 'Fire', propertyAddress: '' }), ['Fire'])).toEqual([
      'Enter the property address.',
    ]);
  });

  it('rejects an incident type from the other line and a zero amount', () => {
    const problems = validateClaimForm(form({ incidentType: 'Storm', amountClaimed: 0 }), ['Collision', 'Theft']);
    expect(problems).toContain('Choose what happened.');
    expect(problems).toContain('Enter an amount greater than zero.');
  });
});

describe('toRequest', () => {
  it('sends only the field for the chosen line, trimmed', () => {
    const motor = toRequest(form());
    expect(motor.vehicleRegistration).toBe('AB12 CDE');
    expect(motor.propertyAddress).toBeNull();
    expect(motor.description).toBe('Rear-ended');

    const property = toRequest(form({ line: 'Property', incidentType: 'Fire' }));
    expect(property.vehicleRegistration).toBeNull();
    expect(property.propertyAddress).toBe('1 Old Address');
  });
});
